Imports System.Diagnostics
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Threading
Imports System.Threading.Tasks
Imports Renci.SshNet

Friend NotInheritable Class ShutdownService
    Private ReadOnly _log As Action(Of String, LogLevel)

    Public Sub New(log As Action(Of String, LogLevel))
        _log = log
    End Sub


    Public Shared Async Function DetectFingerprintAsync(device As DeviceDefinition) As Task(Of String)
        Return Await Task.Run(
            Function()
                Dim capture As String = ""
                Dim info As New ConnectionInfo(device.Host, device.Port, device.UserName,
                                               New NoneAuthenticationMethod(device.UserName)) With {
                    .Timeout = TimeSpan.FromSeconds(6)
                }
                Using client As New SshClient(info)
                    AddHandler client.HostKeyReceived,
                        Sub(sender, args)
                            capture = NormalizeFingerprint(args.FingerPrintSHA256)
                            args.CanTrust = False ' Collect the public fingerprint, refuse authentication.
                        End Sub
                    Try
                        client.Connect()
                    Catch When capture <> ""
                        Return capture
                    End Try
                End Using
                Throw New InvalidOperationException(L10n.T("Nessuna impronta SSH ricevuta.", "No SSH fingerprint received."))
            End Function)
    End Function
    Public Async Function ShutdownRemoteAsync(device As DeviceDefinition, token As CancellationToken) As Task(Of Boolean)
        Dim profile = FindProfile(device.ProfileId)
        If profile Is Nothing OrElse IsLocal(device) OrElse profile.Commands.Count = 0 Then Return False
        If String.IsNullOrEmpty(device.HostKeyFingerprint) Then
            _log(L10n.T($"{device.DisplayName}: verifica l’impronta del server nelle impostazioni SSH prima di avviare.", $"{device.DisplayName}: pin the server fingerprint in SSH keys before starting."), LogLevel.Error)
            Return False
        End If
        Try
            Dim completed = Await Task.Run(
                Function()
                    token.ThrowIfCancellationRequested()
                    Dim secret = SettingsStore.Unprotect(device)
                    Try
                        Using keyStream As New MemoryStream(secret.PrivateKey, False),
                              key As PrivateKeyFile = If(String.IsNullOrEmpty(secret.Passphrase),
                                                        New PrivateKeyFile(keyStream),
                                                        New PrivateKeyFile(keyStream, secret.Passphrase))
                            Dim info As New ConnectionInfo(device.Host, device.Port, device.UserName,
                                                           New PrivateKeyAuthenticationMethod(device.UserName, key)) With {
                                .Timeout = TimeSpan.FromSeconds(10)
                            }
                            Dim mismatch = False
                            Using client As New SshClient(info)
                                AddHandler client.HostKeyReceived,
                                    Sub(sender, args)
                                        args.CanTrust = String.Equals(NormalizeFingerprint(args.FingerPrintSHA256),
                                                                      device.HostKeyFingerprint, StringComparison.Ordinal)
                                        mismatch = Not args.CanTrust
                                    End Sub
                                Try
                                    client.Connect()
                                Catch When mismatch
                                    Throw New InvalidOperationException(L10n.T("L’impronta del server non corrisponde a quella salvata. Connessione rifiutata.", "Server fingerprint differs from the saved one. Connection rejected."))
                                End Try
                                For i = 0 To profile.Commands.Count - 1
                                    token.ThrowIfCancellationRequested()
                                    Using command = client.CreateCommand(profile.Commands(i))
                                        command.CommandTimeout = TimeSpan.FromSeconds(15)
                                        command.Execute()
                                        Dim status = command.ExitStatus
                                        If status Is Nothing OrElse status.Value <> 0 Then
                                            ' The OPNsense profile tries the console menu token before the halt.
                                            ' A nonzero menu-token exit on a shell is expected; the halt itself must succeed.
                                            If device.ProfileId = DeviceCatalog.Opnsense AndAlso i = 0 AndAlso status.HasValue Then
                                                _log(L10n.T($"{device.DisplayName}: il comando del menu ha restituito {status.Value}; proseguo con il comando di spegnimento.", $"{device.DisplayName}: menu command returned {status.Value}; continuing with the existing halt command."), LogLevel.Information)
                                            Else
                                                Throw New InvalidOperationException(L10n.T("Il comando di spegnimento non ha restituito un codice di uscita valido.", "Shutdown command did not return a successful exit status."))
                                            End If
                                        End If
                                    End Using
                                Next
                                Return True
                            End Using
                        End Using
                    Finally
                        CryptographicOperations.ZeroMemory(secret.PrivateKey)
                        secret.Passphrase = ""
                    End Try
                End Function, token)
            If Not completed Then Return False
            Return Await WaitForDeviceShutdownAsync(device, token)
        Catch ex As OperationCanceledException
            _log(L10n.T($"{device.DisplayName}: operazione annullata; un comando già inviato non può essere ritirato.", $"{device.DisplayName}: cancelled; a command already sent cannot be withdrawn."), LogLevel.Warning)
        Catch ex As Exception
            _log(L10n.T($"{device.DisplayName}: impossibile verificare lo spegnimento ({ex.Message}).", $"{device.DisplayName}: shutdown could not be verified ({ex.Message})."), LogLevel.Error)
        End Try
        Return False
    End Function

    Public Function ShutdownLocalWindows() As Boolean
        Try
            Dim startInfo As New ProcessStartInfo With {
                .FileName = Path.Combine(Environment.SystemDirectory, "shutdown.exe"),
                .Arguments = "/s /t 5",
                .UseShellExecute = False,
                .CreateNoWindow = True
            }
            Using process = Diagnostics.Process.Start(startInfo)
                If process Is Nothing OrElse Not process.WaitForExit(3000) OrElse process.ExitCode <> 0 Then
                    _log(L10n.T("Windows non ha confermato la richiesta di spegnimento.", "Shutdown request was not confirmed by Windows."), LogLevel.Error)
                    Return False
                End If
            End Using
            _log(L10n.T("Windows: spegnimento tra 5 secondi. Usa shutdown /a per annullarlo.", "Windows: shutdown in 5 seconds. Use shutdown /a to cancel."), LogLevel.Success)
            Return True
        Catch ex As Exception
            _log(L10n.T($"Windows: spegnimento non riuscito ({ex.Message}).", $"Windows: shutdown failed ({ex.Message})."), LogLevel.Error)
            Return False
        End Try
    End Function

    Private Async Function WaitForDeviceShutdownAsync(device As DeviceDefinition, token As CancellationToken) As Task(Of Boolean)
        Dim consecutive = 0
        For probe = 1 To 24
            token.ThrowIfCancellationRequested()
            If Await ClientIsAliveAsync(device.Host, device.Port, token) Then
                consecutive = 0
            Else
                consecutive += 1
                If consecutive >= 2 Then
                    _log(L10n.T($"{device.DisplayName}: comando accettato; nessuna risposta a due controlli di raggiungibilità.", $"{device.DisplayName}: shutdown accepted; no response to two reachability checks."), LogLevel.Success)
                    Return True
                End If
            End If
            Await Task.Delay(TimeSpan.FromSeconds(4), token)
        Next
        _log(L10n.T($"{device.DisplayName}: ancora raggiungibile oppure spegnimento non confermato.", $"{device.DisplayName}: still reachable or shut down could not be confirmed."), LogLevel.Warning)
        Return False
    End Function
End Class

Friend Module ShutdownSequence
    ' The local process can only be reached after success on every selected remote.
    ' OPNsense is ordered last among remotes so it does not cut access to Debian.
    Public Async Function RunAsync(selected As IEnumerable(Of DeviceDefinition),
                                  remote As Func(Of DeviceDefinition, CancellationToken, Task(Of Boolean)),
                                  local As Func(Of Boolean), token As CancellationToken,
                                  Optional progress As Action(Of DeviceDefinition, Boolean) = Nothing) As Task(Of Boolean)
        Dim targets = selected.ToList()
        If targets.Count = 0 Then Return False
        Dim localDevice = targets.FirstOrDefault(Function(d) IsLocal(d))
        Dim allPassed = True
        For Each device In targets.Where(Function(d) Not IsLocal(d)).
                                  OrderBy(Function(d) If(d.ProfileId = DeviceCatalog.Opnsense, 1, 0))
            If token.IsCancellationRequested Then Return False
            Dim passed As Boolean
            NotifyProgress(progress, device, True)
            Try
                passed = Await remote(device, token)
            Finally
                NotifyProgress(progress, device, False)
            End Try
            If Not passed Then
                allPassed = False
                If localDevice IsNot Nothing Then Return False
            End If
        Next
        If token.IsCancellationRequested OrElse Not allPassed Then Return False
        If localDevice Is Nothing Then Return True
        NotifyProgress(progress, localDevice, True)
        Try
            Return local()
        Finally
            NotifyProgress(progress, localDevice, False)
        End Try
    End Function

    Private Sub NotifyProgress(progress As Action(Of DeviceDefinition, Boolean), device As DeviceDefinition, started As Boolean)
        Try
            progress?.Invoke(device, started)
        Catch ex As Exception
            ' Presentation errors must not change device ordering or shutdown results.
            Debug.WriteLine(ex)
        End Try
    End Sub
End Module
