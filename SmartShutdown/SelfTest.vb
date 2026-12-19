Imports System.Drawing
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Friend Module SelfTest
    Public Sub Run()
        SmartUpdateTests.Run()
        Dim folder = Path.Combine(Path.GetTempPath(), "smartshutdown-test-" & Guid.NewGuid().ToString("N"))
        Try
            Dim pathName = Path.Combine(folder, "test-devices.json")
            Dim store As New SettingsStore(pathName)
            Dim config = store.Load()
            Check(config.Devices.Count = 1 AndAlso IsLocal(config.Devices(0)), "default PC")
            Dim local = config.Devices(0)
            Dim deb As New DeviceDefinition With {.DisplayName = "Test Debian", .ProfileId = DeviceCatalog.Debian, .Host = "192.0.2.1",
                                                  .UserName = "tester"}
            Dim router As New DeviceDefinition With {.DisplayName = "Test OPNsense", .ProfileId = DeviceCatalog.Opnsense, .Host = "192.0.2.2",
                                                     .UserName = "tester"}
            Check(FindProfile(deb.ProfileId).Commands.SequenceEqual({"poweroff"}), "Debian procedure")
            Check(FindProfile(router.ProfileId).Commands.SequenceEqual({"8", DeviceCatalog.OpnsenseScheduledPowerOff}), "OPNsense procedure")
            Dim nas As New DeviceDefinition With {.DisplayName = "Test NAS", .ProfileId = DeviceCatalog.Asustor,
                                                  .Host = "192.0.2.3", .UserName = "tester"}
            Dim nasCommands = FindProfile(nas.ProfileId).Commands
            Check(Not IsLocal(nas) AndAlso nasCommands.Count = 1 AndAlso
                  nasCommands(0).Contains("exec /sbin/poweroff") AndAlso
                  nasCommands(0).Contains("exec sudo -n /sbin/poweroff") AndAlso
                  Not nasCommands(0).Contains(" -f"), "ADM native, noninteractive shutdown command")
            Dim secret = New StoredSecrets With {.PrivateKey = Encoding.UTF8.GetBytes("test-private-key-7462"), .Passphrase = "test-passphrase-8955"}
            deb.CredentialBlob = SettingsStore.Protect(deb.Id, secret)
            Dim passwords As New StoredPasswords With {
                .SshPassword = "synthetic-ssh-password-357", .SudoPassword = "synthetic-sudo-password-748"}
            nas.PasswordBlob = SettingsStore.ProtectPasswords(nas, passwords)
            config.Devices.AddRange({deb, router, nas})
            store.Save(config)
            Dim json = File.ReadAllText(pathName)
            Check(Not json.Contains(secret.Passphrase) AndAlso Not json.Contains("test-private-key") AndAlso
                  Not json.Contains(Convert.ToBase64String(secret.PrivateKey)), "plaintext not serialized")
            Check(Not json.Contains(passwords.SshPassword) AndAlso Not json.Contains(passwords.SudoPassword), "passwords not serialized in plaintext")
            Dim savedNas = store.Load().Devices.Single(Function(d) d.Id = nas.Id)
            Dim restoredPasswords = SettingsStore.UnprotectPasswords(savedNas)
            Check(savedNas.CredentialBlob Is Nothing AndAlso SettingsStore.HasSshCredential(savedNas) AndAlso
                  restoredPasswords.SshPassword = passwords.SshPassword AndAlso restoredPasswords.SudoPassword = passwords.SudoPassword,
                  "password-only login and sudo round trip")
            Dim otherUser = savedNas.Copy()
            otherUser.UserName = "someone-else"
            Check(Not SettingsStore.HasSshCredential(otherUser), "passwords bound to username and endpoint")
            otherUser = savedNas.Copy()
            otherUser.Host = "192.0.2.35"
            Check(Not SettingsStore.HasSshCredential(otherUser), "passwords cannot be loaded on a changed endpoint")
            Dim sudoOnly = nas.Copy()
            sudoOnly.PasswordBlob = SettingsStore.ProtectPasswords(sudoOnly, New StoredPasswords With {.SudoPassword = passwords.SudoPassword})
            Check(Not SettingsStore.HasSshCredential(sudoOnly), "sudo-only record cannot sign in")
            Check(SettingsStore.ProtectPasswords(nas, New StoredPasswords()) Is Nothing, "blank passwords remove the record")
            Check(Not SettingsStore.ValidPassword("abc" & vbLf & "def"), "no multiline sudo password")
            Dim restored = SettingsStore.Unprotect(store.Load().Devices.Single(Function(d) d.Id = deb.Id))
            Check(restored.Passphrase = secret.Passphrase AndAlso restored.PrivateKey.SequenceEqual(secret.PrivateKey), "round trip")
            Dim swapped = deb.Copy()
            swapped.Id = router.Id
            Dim denied = False
            Try
                SettingsStore.Unprotect(swapped)
            Catch ex As CryptographicException
                denied = True
            End Try
            Check(denied, "secret bound to host")

            Dim calls As New List(Of String)
            Dim stopLocal As Func(Of Boolean) = Function()
                                                     calls.Add("local")
                                                     Return True
                                                 End Function
            Dim fail = ShutdownSequence.RunAsync({local, router, deb}, Function(d, token)
                                                                           calls.Add(d.ProfileId)
                                                                           Return Task.FromResult(False)
                                                                       End Function, stopLocal, CancellationToken.None).GetAwaiter().GetResult()
            Check(Not fail AndAlso calls.SequenceEqual({DeviceCatalog.Debian}), "failed remote keeps local on and aborts remaining hosts")

            calls.Clear()
            Dim ok = ShutdownSequence.RunAsync({local, router, deb}, Function(d, token)
                                                                         calls.Add(d.ProfileId)
                                                                         Return Task.FromResult(True)
                                                                     End Function, stopLocal, CancellationToken.None).GetAwaiter().GetResult()
            Check(ok AndAlso calls.SequenceEqual({DeviceCatalog.Debian, DeviceCatalog.Opnsense, "local"}), "local last only on success")

            calls.Clear()
            Using cts As New CancellationTokenSource()
                Dim cancelled = ShutdownSequence.RunAsync({deb, local}, Function(d, token)
                                                                             cts.Cancel()
                                                                             Return Task.FromResult(True)
                                                                         End Function, stopLocal, cts.Token).GetAwaiter().GetResult()
                Check(Not cancelled AndAlso calls.Count = 0, "cancel before local")
            End Using

            calls.Clear()
            Dim failedNas = ShutdownSequence.RunAsync({local, nas}, Function(d, token)
                                                                         calls.Add(d.ProfileId)
                                                                         Return Task.FromResult(False)
                                                                     End Function, stopLocal, CancellationToken.None).GetAwaiter().GetResult()
            Check(Not failedNas AndAlso calls.SequenceEqual({DeviceCatalog.Asustor}), "unverified ADM shutdown keeps local PC on")
            Check(store.Load().Devices.Any(Function(d) d.ProfileId = DeviceCatalog.Asustor), "ADM preset round trip")
            Check(ShutdownService.PrivilegedShutdownCommand(DeviceCatalog.Debian) = "/sbin/poweroff" AndAlso
                  ShutdownService.PrivilegedShutdownCommand(DeviceCatalog.Asustor) = "/sbin/poweroff" AndAlso
                  ShutdownService.PrivilegedShutdownCommand(DeviceCatalog.Opnsense) = "/usr/local/etc/rc.halt" AndAlso
                  ShutdownService.PrivilegedShutdownCommand(DeviceCatalog.Windows) Is Nothing, "fixed sudo preset commands")
            Using matching As New MemoryStream(Encoding.ASCII.GetBytes("message:Q0123abcd:")),
                  unexpected As New MemoryStream(Encoding.ASCII.GetBytes("Password:")),
                  tooLong As New MemoryStream(Encoding.ASCII.GetBytes(New String("a"c, 4096) & "Q0123abcd:"))
                Check(ShutdownService.ReadSudoPrompt(matching, "Q0123abcd:"), "recognize sudo-specific prompt")
                Check(Not ShutdownService.ReadSudoPrompt(unexpected, "Q0123abcd:"), "ignore unrelated prompt")
                Check(Not ShutdownService.ReadSudoPrompt(tooLong, "Q0123abcd:"), "bound sudo stderr scanning")
            End Using
            Dim legacyCalls As New List(Of String)
            Dim legacy As Func(Of String, Boolean, Integer?) =
                Function(request, halt)
                    legacyCalls.Add(request)
                    Return If(halt, CType(0, Integer?), CType(127, Integer?))
                End Function
            Check(ShutdownService.RunLegacyOpnsense(legacy, CancellationToken.None) AndAlso
                  legacyCalls.SequenceEqual({"8", DeviceCatalog.OpnsenseScheduledPowerOff}), "ProtectLi command order without an immediate halt")
            Check(DeviceCatalog.OpnsenseScheduledPowerOff.Contains("test ""$(/usr/bin/id -u)"" = 0 && test -x /usr/local/etc/rc.halt") AndAlso
                  DeviceCatalog.OpnsenseScheduledPowerOff.Contains("/usr/sbin/daemon -f /bin/sh -c ""/bin/sleep 5 && exec /usr/local/etc/rc.halt"""),
                  "root and executable checks before detached delayed native halt")
            Check(Not ShutdownService.RunLegacyOpnsense(Function(request, halt) Nothing, CancellationToken.None),
                  "missing halt exit status is not acknowledgement")
            Dim legacyDenied = False
            Try
                ShutdownService.RunLegacyOpnsense(Function(request, halt) If(halt, 1, 0), CancellationToken.None)
            Catch ex As Exception
                legacyDenied = True
            End Try
            Check(legacyDenied, "explicit halt rejection is not success")
            CheckProgress(deb, router, local)
            CheckParallelAsync(deb, nas, router, local).GetAwaiter().GetResult()

            ' Construct and lay out the real product window using only the isolated fixture.
            Using form As New SSMainForm(store)
                form.CreateControl()
                form.PerformLayout()
                Check(form.Width >= 640 AndAlso form.Text = "SmartShutdown", "product window")
                form.ClientSize = New Size(650, 505)
                form.PerformLayout()
                Check(form.Controls.Count = 1, "narrow layout")
            End Using
        Finally
            If Directory.Exists(folder) Then Directory.Delete(folder, True)
        End Try
    End Sub

    Private Async Function CheckParallelAsync(deb As DeviceDefinition, nas As DeviceDefinition, router As DeviceDefinition, local As DeviceDefinition) As Task
        Dim gate As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim started As New List(Of String)
        Dim batch = ShutdownSequence.RunAsync({local, router, deb, nas},
            Function(d, token)
                started.Add(d.ProfileId)
                Return If(d Is router, Task.FromResult(True), gate.Task)
            End Function,
            Function()
                started.Add("local")
                Return True
            End Function, CancellationToken.None)
        Dim bothStarted = started.SequenceEqual({DeviceCatalog.Debian, DeviceCatalog.Asustor})
        gate.SetResult(True)
        Check(Await batch.WaitAsync(TimeSpan.FromSeconds(3)) AndAlso bothStarted AndAlso
              started.SequenceEqual({DeviceCatalog.Debian, DeviceCatalog.Asustor, DeviceCatalog.Opnsense, "local"}),
              "parallel hosts start before any completes; gateway waits; local last")
        Check(ShutdownSequence.EffectiveGroup(router) = ShutdownSequence.AutomaticGatewayGroup, "existing OPNsense defaults to deferred")
        Dim independent = router.Copy()
        independent.ShutdownGroup = 1
        Dim waiting As New TaskCompletionSource(Of Boolean)(TaskCreationOptions.RunContinuationsAsynchronously)
        Dim seen As New List(Of String)
        Dim localCalled = False
        Dim failed = ShutdownSequence.RunAsync({local, independent, deb, nas},
            Function(d, token)
                seen.Add(d.ProfileId)
                Return If(d Is deb, Task.FromResult(False), waiting.Task)
            End Function,
            Function()
                localCalled = True
                Return True
            End Function, CancellationToken.None)
        Dim allStarted = seen.Count = 3 AndAlso Not failed.IsCompleted AndAlso Not localCalled
        waiting.SetResult(True)
        Check(Not Await failed.WaitAsync(TimeSpan.FromSeconds(3)) AndAlso allStarted AndAlso Not localCalled,
              "opt-in router joins the parallel wave; failures wait for in-flight work and block Windows")
        Dim lateNas = nas.Copy()
        lateNas.ShutdownGroup = 9
        Dim earlyRouter = router.Copy()
        earlyRouter.ShutdownGroup = 2
        Dim ordered As New List(Of String)
        Dim custom = Await ShutdownSequence.RunAsync({local, lateNas, earlyRouter, deb},
            Function(d, token)
                ordered.Add(d.ProfileId)
                Return Task.FromResult(True)
            End Function,
            Function()
                ordered.Add("local")
                Return True
            End Function, CancellationToken.None)
        Check(custom AndAlso ordered.SequenceEqual({DeviceCatalog.Debian, DeviceCatalog.Opnsense, DeviceCatalog.Asustor, "local"}),
              "custom order follows group number, not card order")
        Using cancelled As New CancellationTokenSource()
            cancelled.Cancel()
            Dim invoked = False
            Dim result = Await ShutdownSequence.RunAsync({deb, nas, local},
                Function(d, token)
                    invoked = True
                    Return Task.FromResult(True)
                End Function, Function() True, cancelled.Token)
            Check(Not result AndAlso Not invoked, "pre-cancelled batch sends no shutdown requests")
        End Using
    End Function

    Private Sub CheckProgress(deb As DeviceDefinition, router As DeviceDefinition, local As DeviceDefinition)
        Dim events As New List(Of String)
        Dim observe As Action(Of DeviceDefinition, Boolean) =
            Sub(device, started) events.Add(device.ProfileId & If(started, "+", "-"))
        Dim finishLocal As Func(Of Boolean) =
            Function()
                events.Add("local")
                Return True
            End Function
        Dim ok = ShutdownSequence.RunAsync({local, router, deb},
                                           Function(d, token)
                                               events.Add(d.ProfileId)
                                               Return Task.FromResult(True)
                                           End Function, finishLocal, CancellationToken.None, observe).GetAwaiter().GetResult()
        Check(ok AndAlso events.SequenceEqual({deb.ProfileId & "+", deb.ProfileId, deb.ProfileId & "-",
            router.ProfileId & "+", router.ProfileId, router.ProfileId & "-", local.ProfileId & "+", "local", local.ProfileId & "-"}),
            "progress brackets actual starts and stops in shutdown order")

        events.Clear()
        Dim failed = ShutdownSequence.RunAsync({local, router, deb}, Function(d, token) Task.FromResult(False),
                                               finishLocal, CancellationToken.None, observe).GetAwaiter().GetResult()
        Check(Not failed AndAlso events.SequenceEqual({deb.ProfileId & "+", deb.ProfileId & "-"}),
              "progress finishes the failed device and does not start skipped devices")

        events.Clear()
        Using cts As New CancellationTokenSource()
            Dim cancelled = ShutdownSequence.RunAsync({local, deb}, Function(d, token)
                                                                        cts.Cancel()
                                                                        Return Task.FromResult(False)
                                                                    End Function, finishLocal, cts.Token, observe).GetAwaiter().GetResult()
            Check(Not cancelled AndAlso events.SequenceEqual({deb.ProfileId & "+", deb.ProfileId & "-"}),
                  "progress clears the cancelled device without starting local")
        End Using

        events.Clear()
        Dim raised = False
        Try
            ShutdownSequence.RunAsync({deb}, Function(d, token) Task.FromException(Of Boolean)(New IOException("simulated failure")),
                                      finishLocal, CancellationToken.None, observe).GetAwaiter().GetResult()
        Catch ex As IOException
            raised = True
        End Try
        Check(raised AndAlso events.SequenceEqual({deb.ProfileId & "+", deb.ProfileId & "-"}),
              "progress clears even if the device procedure throws")
    End Sub

    Private Sub Check(condition As Boolean, label As String)
        If Not condition Then Throw New InvalidOperationException("Self-test: " & label)
    End Sub
End Module
