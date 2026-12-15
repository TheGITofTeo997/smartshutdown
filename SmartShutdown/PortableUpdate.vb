Imports System.Diagnostics
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

' All swaps are scoped to a single portable executable and unique sibling files.
Friend Module PortableUpdate
    Private Const HelperArg As String = "--apply-portable-update"
    Private Const ReadyArg As String = "--portable-update-started"

    Friend Function CurrentPortablePath() As String
        Dim pathName = Environment.ProcessPath
        If String.IsNullOrEmpty(pathName) OrElse Not String.Equals(Path.GetExtension(pathName), ".exe", StringComparison.OrdinalIgnoreCase) OrElse
            Not String.IsNullOrEmpty(GetType(SSMainForm).Assembly.Location) Then
            Throw New IOException(L10n.T("L'aggiornamento automatico richiede l'EXE portatile.", "Automatic updating requires the portable EXE."))
        End If
        ValidateTarget(pathName)
        Return pathName
    End Function

    Private Sub ValidateTarget(pathName As String)
        If Not Path.IsPathFullyQualified(pathName) OrElse pathName.StartsWith("\\", StringComparison.Ordinal) OrElse
            Not String.Equals(Path.GetExtension(pathName), ".exe", StringComparison.OrdinalIgnoreCase) OrElse
            (File.GetAttributes(pathName) And (FileAttributes.Directory Or FileAttributes.ReparsePoint)) <> 0 Then
            Throw New IOException("Unsafe executable path.")
        End If
        Dim folder = New DirectoryInfo(Path.GetDirectoryName(pathName))
        While folder IsNot Nothing
            If (folder.Attributes And FileAttributes.ReparsePoint) <> 0 Then Throw New IOException("Unsafe executable folder.")
            folder = folder.Parent
        End While
    End Sub

    Private Function Artifact(target As String, nonce As String, suffix As String) As String
        If Not Regex.IsMatch(nonce, "\A[0-9a-f]{32}\z", RegexOptions.CultureInvariant) Then Throw New ArgumentException("Invalid update identifier.")
        Return Path.Combine(Path.GetDirectoryName(target), ".SmartShutdown-update-" & nonce & suffix)
    End Function

    Private Function Channel(nonce As String, suffix As String) As String
        Return "Local\SmartShutdown.update." & nonce & "." & suffix
    End Function

    Friend Async Function PrepareAndCloseAsync(form As Form, update As SmartUpdate, target As String,
                                                mayClose As Func(Of Boolean), token As CancellationToken) As Task(Of Boolean)
        Dim nonce = Guid.NewGuid().ToString("N")
        Dim staged = Artifact(target, nonce, ".incoming")
        Dim helper = Artifact(target, nonce, ".helper.exe")
        Dim ownedStage = False
        Dim ownedHelper = False
        Dim committed = False
        Try
            Await SmartUpdates.DownloadAsync(update, staged, token)
            ownedStage = True
            If Not mayClose() OrElse token.IsCancellationRequested Then Return False

            ' Prepare the helper without closing the app. It won't swap without FormClosed.
            File.Copy(target, helper, overwrite:=False)
            ownedHelper = True
            Using ready As New EventWaitHandle(False, EventResetMode.ManualReset, Channel(nonce, "ready")),
                  commit As New EventWaitHandle(False, EventResetMode.ManualReset, Channel(nonce, "commit")),
                  worker = StartProcess(helper, False, HelperArg, target, nonce, Environment.ProcessId.ToString(Globalization.CultureInfo.InvariantCulture), update.Digest, update.Size.ToString(Globalization.CultureInfo.InvariantCulture))
                Try
                    Dim listening = Await Task.Run(Function() ready.WaitOne(TimeSpan.FromSeconds(10)))
                    If Not listening Then Throw New IOException("Update helper did not start.")
                    If Not mayClose() OrElse token.IsCancellationRequested Then Return False

                    Dim onClosed As FormClosedEventHandler =
                        Sub(sender, args)
                            commit.Set()
                            committed = True
                        End Sub
                    AddHandler form.FormClosed, onClosed
                    Try
                        form.Close()
                    Finally
                        RemoveHandler form.FormClosed, onClosed
                    End Try
                    Return committed
                Finally
                    If Not committed AndAlso Not worker.HasExited Then
                        Try
                            worker.Kill()
                            worker.WaitForExit(2000)
                        Catch ex As InvalidOperationException
                        End Try
                    End If
                End Try
            End Using
        Finally
            If Not committed Then
                If ownedStage Then TryDelete(staged)
                If ownedHelper Then TryDelete(helper)
            End If
        End Try
    End Function

    Private Function StartProcess(fileName As String, useShell As Boolean, ParamArray arguments As String()) As Process
        Dim info As New ProcessStartInfo(fileName) With {
            .UseShellExecute = useShell,
            .WorkingDirectory = Path.GetDirectoryName(fileName)
        }
        For Each arg In arguments
            info.ArgumentList.Add(arg)
        Next
        Dim result = Process.Start(info)
        If result Is Nothing Then Throw New IOException("Process did not start.")
        Return result
    End Function

    Friend Function RunHelper(args As String()) As Integer?
        If args.Length = 0 OrElse args(0) <> HelperArg Then Return Nothing
        If args.Length <> 6 Then Return 2
        Dim target = args(1)
        Dim nonce = args(2)
        Dim staged As String = Nothing
        Dim backup As String = Nothing
        Dim backedUp = False
        Dim movedUpdate = False
        Dim committed = False
        Dim oldExited = False
        Try
            ValidateTarget(target)
            Dim actualHelper = Artifact(target, nonce, ".helper.exe")
            If Not String.Equals(Environment.ProcessPath, actualHelper, StringComparison.OrdinalIgnoreCase) Then Return 2
            Dim pid As Integer
            Dim bytes As Long
            If Not Integer.TryParse(args(3), pid) OrElse Not Long.TryParse(args(5), bytes) OrElse bytes <= 0 OrElse bytes > 134217728 OrElse
                Not Regex.IsMatch(args(4), "\A[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) Then Return 2
            staged = Artifact(target, nonce, ".incoming")
            backup = Artifact(target, nonce, ".previous.exe")
            Using caller = Process.GetProcessById(pid),
                  ready = EventWaitHandle.OpenExisting(Channel(nonce, "ready")),
                  commit = EventWaitHandle.OpenExisting(Channel(nonce, "commit"))
                If Not String.Equals(caller.MainModule.FileName, target, StringComparison.OrdinalIgnoreCase) Then Return 2
                ready.Set()
                If Not commit.WaitOne(TimeSpan.FromSeconds(30)) Then
                    TryDelete(staged)
                    Return 3
                End If
                committed = True
                If Not caller.WaitForExit(30000) Then Throw New IOException("The old app did not exit.")
                oldExited = True
            End Using

            If (File.GetAttributes(staged) And (FileAttributes.ReparsePoint Or FileAttributes.Directory)) <> 0 Then Throw New IOException("Invalid update file.")
            ' No writers may change the verified payload while it is being moved.
            Using payload As New FileStream(staged, FileMode.Open, FileAccess.Read, FileShare.Read Or FileShare.Delete)
                If payload.Length <> bytes OrElse Not String.Equals(Convert.ToHexString(SHA256.HashData(payload)), args(4), StringComparison.OrdinalIgnoreCase) Then
                    Throw New InvalidDataException("Staged update failed integrity verification.")
                End If
                ' Make a byte-for-byte sibling backup before the single atomic rename.
                ' File.Replace merges alternate streams; rename keeps each EXE's own Internet zone.
                Using original As New FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read Or FileShare.Delete)
                    File.Copy(target, backup, False)
                    backedUp = True
                End Using
                File.Move(staged, target, True)
                movedUpdate = True
            End Using

            Using started As New EventWaitHandle(False, EventResetMode.ManualReset, Channel(nonce, "shown")),
                  child = StartProcess(target, True, ReadyArg, nonce, Environment.ProcessId.ToString(Globalization.CultureInfo.InvariantCulture))
                Dim running = False
                For i = 1 To 225
                    If started.WaitOne(200) Then
                        running = Not child.HasExited
                        Exit For
                    End If
                    If child.HasExited Then Exit For
                Next
                If Not running Then
                    If Not child.HasExited Then
                        child.Kill()
                        If Not child.WaitForExit(5000) Then Throw New IOException("The updated app did not close.")
                    End If
                    Throw New IOException("The updated app did not confirm startup.")
                End If
            End Using
            TryDelete(backup)
            Return 0
        Catch
            If Not committed Then Return 2
            If Not oldExited Then
                TryDelete(staged)
                Return 1
            End If
            Try
                If movedUpdate Then
                    ValidateTarget(target)
                    Using current As New FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read Or FileShare.Delete)
                        If Not String.Equals(Convert.ToHexString(SHA256.HashData(current)), args(4), StringComparison.OrdinalIgnoreCase) Then
                            Throw New IOException("The current executable changed during the update.")
                        End If
                    End Using
                    File.Move(backup, target, True)
                ElseIf backedUp Then
                    TryDelete(backup)
                End If
                TryDelete(staged)
                MessageBox.Show(L10n.T("Aggiornamento non applicato. Riapro la versione precedente.",
                                      "The update was not applied. The previous version will reopen."),
                                "SmartShutdown", MessageBoxButtons.OK, MessageBoxIcon.Warning)
                Using started As New EventWaitHandle(False, EventResetMode.ManualReset, Channel(nonce, "shown")),
                      child = StartProcess(target, True, ReadyArg, nonce, Environment.ProcessId.ToString(Globalization.CultureInfo.InvariantCulture))
                    started.WaitOne(TimeSpan.FromSeconds(15))
                End Using
            Catch
                MessageBox.Show(L10n.T("Impossibile ripristinare automaticamente l'EXE. Non eliminare la copia precedente, se presente:",
                                      "Could not restore the executable automatically. Keep the previous copy, if present:") &
                                Environment.NewLine & backup, "SmartShutdown", MessageBoxButtons.OK, MessageBoxIcon.Error)
            End Try
            Return 1
        End Try
    End Function

    Friend Sub RegisterStarted(form As Form, args As String())
        If args.Length <> 3 OrElse args(0) <> ReadyArg Then Return
        Dim nonce = args(1)
        Dim pid As Integer
        If Not Integer.TryParse(args(2), pid) Then Return
        AddHandler form.Shown, Sub()
                                   Try
                                       Dim helper = Artifact(CurrentPortablePath(), nonce, ".helper.exe")
                                       Dim worker = Process.GetProcessById(pid)
                                       Try
                                           If Not String.Equals(worker.MainModule.FileName, helper, StringComparison.OrdinalIgnoreCase) Then
                                               worker.Dispose()
                                               Return
                                           End If
                                           Using response = EventWaitHandle.OpenExisting(Channel(nonce, "shown"))
                                               response.Set()
                                           End Using
                                       Catch
                                           worker.Dispose()
                                           Throw
                                       End Try
                                       Dim cleanup = Task.Run(
                                           Sub()
                                               Using worker
                                                   If worker.WaitForExit(60000) Then TryDelete(helper)
                                               End Using
                                           End Sub)
                                   Catch
                                       ' The helper handles a missing startup acknowledgement.
                                   End Try
                               End Sub
    End Sub

    Friend Function IsUpdateRestart(args As String()) As Boolean
        Return args.Length = 3 AndAlso args(0) = ReadyArg
    End Function

    Private Sub TryDelete(pathName As String)
        Try
            If pathName IsNot Nothing Then File.Delete(pathName)
        Catch ex As IOException
        Catch ex As UnauthorizedAccessException
        End Try
    End Sub
End Module
