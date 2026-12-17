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
        If Not SSMainForm.ValidateFingerprint(If(device.HostKeyFingerprint, "")) Then
            _log(L10n.T($"{device.DisplayName}: verifica l'impronta del server nelle impostazioni SSH prima di avviare.", $"{device.DisplayName}: pin the server fingerprint in SSH keys before starting."), LogLevel.Error)
            Return False
        End If
        Try
            Await Task.Run(
                Sub()
                    token.ThrowIfCancellationRequested()
                    Dim passwords = SettingsStore.UnprotectPasswords(device)
                    Try
                        If device.CredentialBlob IsNot Nothing AndAlso device.CredentialBlob.Length > 0 Then
                            ' Never fall back to password authentication after rejecting a configured key.
                            Dim secret = SettingsStore.Unprotect(device)
                            Try
                                Using keyStream As New MemoryStream(secret.PrivateKey, False),
                                      key As PrivateKeyFile = If(String.IsNullOrEmpty(secret.Passphrase),
                                                                New PrivateKeyFile(keyStream),
                                                                New PrivateKeyFile(keyStream, secret.Passphrase))
                                    ExecuteRemote(device, profile, New PrivateKeyAuthenticationMethod(device.UserName, key), passwords.SudoPassword, token)
                                End Using
                            Finally
                                CryptographicOperations.ZeroMemory(secret.PrivateKey)
                                secret.Passphrase = ""
                            End Try
                        ElseIf Not String.IsNullOrEmpty(passwords.SshPassword) Then
                            Using auth As New PasswordAuthenticationMethod(device.UserName, passwords.SshPassword)
                                ExecuteRemote(device, profile, auth, passwords.SudoPassword, token)
                            End Using
                        Else
                            Throw New RemoteShutdownException(L10n.T("Nessuna chiave o password SSH configurata.", "No SSH key or SSH password configured."))
                        End If
                    Finally
                        passwords.SshPassword = ""
                        passwords.SudoPassword = ""
                    End Try
                End Sub, token)
            token.ThrowIfCancellationRequested()
            Return Await WaitForDeviceShutdownAsync(device, token)
        Catch ex As OperationCanceledException
            _log(L10n.T($"{device.DisplayName}: operazione annullata; un comando già inviato non può essere ritirato.", $"{device.DisplayName}: cancelled; a command already sent cannot be withdrawn."), LogLevel.Warning)
        Catch ex As RemoteShutdownException
            ' Only messages we construct ourselves may be logged for credential-bearing operations.
            _log($"{device.DisplayName}: {ex.Message}", LogLevel.Error)
        Catch ex As Renci.SshNet.Common.SshAuthenticationException
            _log(L10n.T($"{device.DisplayName}: autenticazione SSH rifiutata.", $"{device.DisplayName}: SSH authentication rejected."), LogLevel.Error)
        Catch ex As Exception
            _log(L10n.T($"{device.DisplayName}: impossibile verificare lo spegnimento. Controlla la connessione e le credenziali.", $"{device.DisplayName}: shutdown could not be verified. Check the connection and credentials."), LogLevel.Error)
        End Try
        Return False
    End Function

    Private Sub ExecuteRemote(device As DeviceDefinition, profile As DeviceProfile, authentication As AuthenticationMethod,
                              sudoPassword As String, token As CancellationToken)
        Dim info As New ConnectionInfo(device.Host, device.Port, device.UserName, authentication) With {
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
                Throw New RemoteShutdownException(L10n.T("L'impronta del server non corrisponde a quella salvata. Connessione rifiutata.",
                                                         "Server fingerprint differs from the saved one. Connection rejected."))
            End Try
            token.ThrowIfCancellationRequested()
            If Not String.IsNullOrEmpty(sudoPassword) Then
                ExecutePrivilegedShutdown(client, profile.Id, sudoPassword, token)
                Return
            End If

            For Each request In profile.Commands
                token.ThrowIfCancellationRequested()
                Dim wireCommand = If(profile.Id = DeviceCatalog.Opnsense, request & " </dev/null >/dev/null 2>&1", request)
                Using command = client.CreateCommand(wireCommand)
                    command.CommandTimeout = TimeSpan.FromSeconds(15)
                    Try
                        command.ExecuteAsync(token).GetAwaiter().GetResult()
                    Catch ex As Renci.SshNet.Common.SshConnectionException When _
                        profile.Id = DeviceCatalog.Opnsense AndAlso command.ExitStatus.GetValueOrDefault(-1) = 0
                        ' The authenticated server already acknowledged the native request.
                    End Try
                    If command.ExitStatus.GetValueOrDefault(-1) <> 0 Then Throw ShutdownNotAcknowledged()
                End Using
            Next
        End Using
    End Sub

    Friend Shared Function PrivilegedShutdownCommand(profileId As String) As String
        Select Case profileId
            Case DeviceCatalog.Debian, DeviceCatalog.Asustor
                Return "/sbin/poweroff"
            Case DeviceCatalog.Opnsense
                Return DeviceCatalog.OpnsensePowerOff
            Case Else
                Return Nothing
        End Select
    End Function

    Private Shared Sub ExecutePrivilegedShutdown(client As SshClient, profileId As String, password As String, token As CancellationToken)
        Dim powerOff = PrivilegedShutdownCommand(profileId)
        If powerOff Is Nothing Then Throw ShutdownNotAcknowledged()

        ' Ask the pinned host for its effective UID, not what the user typed as a login name.
        Dim uid As UInteger
        Using identity = client.CreateCommand("id -u")
            identity.CommandTimeout = TimeSpan.FromSeconds(10)
            identity.ExecuteAsync(token).GetAwaiter().GetResult()
            If identity.ExitStatus.GetValueOrDefault(-1) <> 0 OrElse
                Not UInteger.TryParse(identity.Result.Trim(), Globalization.NumberStyles.None, Globalization.CultureInfo.InvariantCulture, uid) Then
                Throw New RemoteShutdownException(L10n.T("Impossibile verificare l'utente remoto.", "Could not verify the remote user."))
            End If
        End Using
        token.ThrowIfCancellationRequested()
        If uid = 0UI Then
            Using direct = client.CreateCommand(If(profileId = DeviceCatalog.Opnsense, powerOff & " </dev/null >/dev/null 2>&1", powerOff))
                direct.CommandTimeout = TimeSpan.FromSeconds(15)
                direct.ExecuteAsync(token).GetAwaiter().GetResult()
                If direct.ExitStatus.GetValueOrDefault(-1) <> 0 Then Throw ShutdownNotAcknowledged()
            End Using
            Return
        End If

        If password.IndexOfAny({ChrW(0), ChrW(10), ChrW(13)}) >= 0 Then
            Throw New RemoteShutdownException(L10n.T("Password sudo non valida.", "Invalid sudo password."))
        End If
        ' Q does not repeat within this marker. It uses only shell-safe characters.
        Dim marker = "Q" & Guid.NewGuid().ToString("N") & ":"
        Using command = client.CreateCommand("sudo -S -k -p " & marker & " -- " & powerOff)
            command.CommandTimeout = TimeSpan.FromSeconds(15)
            Dim execution = command.ExecuteAsync(token)
            Dim input As Stream = Nothing
            If Not execution.IsCompleted Then
                Try
                    input = command.CreateInputStream()
                Catch ex As InvalidOperationException When execution.IsCompleted
                    ' The NOPASSWD or denied command may have completed before opening stdin.
                End Try
            End If
            If input IsNot Nothing Then
                Using input
                    Dim prompted = Task.Run(Function() ReadSudoPrompt(command.ExtendedOutputStream, marker), token).
                        WaitAsync(TimeSpan.FromSeconds(15), token).GetAwaiter().GetResult()
                    token.ThrowIfCancellationRequested()
                    ' Send once, only after sudo itself prompts on stderr. A NOPASSWD invocation
                    ' receives no password, and shutdown programs will never get a leftover line.
                    If prompted AndAlso Not execution.IsCompleted Then
                        Dim buffer(System.Text.Encoding.UTF8.GetByteCount(password)) As Byte
                        Try
                            Dim count = System.Text.Encoding.UTF8.GetBytes(password, 0, password.Length, buffer, 0)
                            buffer(count) = 10
                            input.Write(buffer, 0, count + 1)
                        Finally
                            CryptographicOperations.ZeroMemory(buffer)
                        End Try
                    End If
                End Using
            End If
            Try
                execution.WaitAsync(TimeSpan.FromSeconds(15), token).GetAwaiter().GetResult()
            Catch ex As Renci.SshNet.Common.SshConnectionException When _
                profileId = DeviceCatalog.Opnsense AndAlso command.ExitStatus.GetValueOrDefault(-1) = 0
                ' The authenticated server already acknowledged the native request.
            End Try
            If command.ExitStatus.GetValueOrDefault(-1) <> 0 Then
                Throw New RemoteShutdownException(L10n.T("Spegnimento con sudo non confermato. Controlla password e permessi; non viene effettuato un secondo tentativo.",
                                                         "Shutdown through sudo was not confirmed. Check the password and permissions; no retry is attempted."))
            End If
        End Using
    End Sub

    Friend Shared Function ReadSudoPrompt(errorStream As Stream, marker As String) As Boolean
        Dim expected = System.Text.Encoding.ASCII.GetBytes(marker)
        Dim matched = 0
        ' Bound scanning even if an SSH server sends excessive stderr; never log that output.
        For index = 0 To 4095
            Dim value = errorStream.ReadByte()
            If value < 0 Then Return False
            If value = expected(matched) Then
                matched += 1
                If matched = expected.Length Then Return True
            Else
                matched = If(value = expected(0), 1, 0)
            End If
        Next
        Return False
    End Function

    Private Shared Function ShutdownNotAcknowledged() As RemoteShutdownException
        Return New RemoteShutdownException(L10n.T("Il comando di spegnimento non ha restituito un codice di uscita valido.",
                                                  "Shutdown command did not return a successful exit status."))
    End Function

    Private NotInheritable Class RemoteShutdownException
        Inherits Exception

        Public Sub New(message As String)
            MyBase.New(message)
        End Sub
    End Class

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
    ' Groups run in ascending order. Every device within a group starts before waiting for a result.
    Public Async Function RunAsync(selected As IEnumerable(Of DeviceDefinition),
                                  remote As Func(Of DeviceDefinition, CancellationToken, Task(Of Boolean)),
                                  local As Func(Of Boolean), token As CancellationToken,
                                  Optional progress As Action(Of DeviceDefinition, Boolean) = Nothing) As Task(Of Boolean)
        Dim targets = selected.ToList()
        If targets.Count = 0 OrElse token.IsCancellationRequested Then Return False
        Dim localDevice = targets.FirstOrDefault(Function(d) IsLocal(d))
        Dim groups = targets.Where(Function(d) Not IsLocal(d)).GroupBy(AddressOf EffectiveGroup).
            OrderBy(Function(g) g.Key)
        For Each group In groups
            Dim wave = group.Select(Function(d) RunRemoteAsync(d, remote, token, progress)).ToArray()
            Dim results = Await Task.WhenAll(wave)
            If token.IsCancellationRequested OrElse results.Any(Function(passed) Not passed) Then Return False
        Next
        If token.IsCancellationRequested Then Return False
        If localDevice Is Nothing Then Return True
        NotifyProgress(progress, localDevice, True)
        Try
            Return local()
        Finally
            NotifyProgress(progress, localDevice, False)
        End Try
    End Function

    Friend Const AutomaticGatewayGroup As Integer = 100

    Friend Function EffectiveGroup(device As DeviceDefinition) As Integer
        If IsLocal(device) Then Return Integer.MaxValue
        If device.ShutdownGroup >= 1 AndAlso device.ShutdownGroup <= 99 Then Return device.ShutdownGroup
        Return If(device.ProfileId = DeviceCatalog.Opnsense, AutomaticGatewayGroup, 1)
    End Function

    Private Async Function RunRemoteAsync(device As DeviceDefinition,
                                          remote As Func(Of DeviceDefinition, CancellationToken, Task(Of Boolean)),
                                          token As CancellationToken,
                                          progress As Action(Of DeviceDefinition, Boolean)) As Task(Of Boolean)
        If token.IsCancellationRequested Then Return False
        NotifyProgress(progress, device, True)
        Try
            Return Await remote(device, token)
        Catch ex As OperationCanceledException When token.IsCancellationRequested
            Return False
        Finally
            NotifyProgress(progress, device, False)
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
