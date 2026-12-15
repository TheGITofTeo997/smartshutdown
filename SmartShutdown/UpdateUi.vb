Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Partial Friend NotInheritable Class SSMainForm
    Private ReadOnly _updateLifetime As New CancellationTokenSource()
    Private _checkingUpdate As Boolean
    Private _updateDisposed As Boolean

    Private Function PlaceUpdateButton(footer As TableLayoutPanel, autoCheck As Boolean) As Button
        Dim update = MakeButton(L10n.T("Aggiornamenti", "Updates"))
        update.Name = "UpdateButton"
        update.Dock = DockStyle.Fill
        update.AccessibleName = L10n.T("Controlla aggiornamenti", "Check for updates")
        footer.Controls.Add(update, 2, 0)
        Dim normalText = update.Text
        AddHandler update.Click, Async Sub() Await CheckForUpdateAsync(update, normalText, True)
        If autoCheck Then AddHandler Shown, Async Sub() Await CheckForUpdateAsync(update, normalText, False)
        AddHandler Disposed, Sub()
                                 If _updateDisposed Then Return
                                 _updateDisposed = True
                                 _updateLifetime.Cancel()
                                 _updateLifetime.Dispose()
                             End Sub
        Return update
    End Function

    Private Async Function CheckForUpdateAsync(button As Button, normalText As String, userInitiated As Boolean) As Task
        If _checkingUpdate OrElse IsDisposed Then Return
        _checkingUpdate = True
        Dim token = _updateLifetime.Token
        Dim accepted = False
        button.Enabled = False
        If userInitiated Then button.Text = L10n.T("Controllo...", "Checking...")
        Try
            Dim installed = GetType(SSMainForm).Assembly.GetName().Version
            Dim release = Await SmartUpdates.CheckAsync(installed, token)
            If IsDisposed OrElse token.IsCancellationRequested Then Return
            ' Never interrupt the confirmation or execution of a shutdown.
            If _running IsNot Nothing OrElse Not Enabled OrElse WindowState = FormWindowState.Minimized Then Return
            If release Is Nothing Then
                If userInitiated Then MessageBox.Show(Me, L10n.T("SmartShutdown è già aggiornato.", "SmartShutdown is up to date."),
                                                       "SmartShutdown", MessageBoxButtons.OK, MessageBoxIcon.Information)
                Return
            End If
            Dim ver = release.Version.ToString(3)
            Dim ask = L10n.T($"SmartShutdown {ver} è disponibile. Scaricare e installare l'aggiornamento?",
                            $"SmartShutdown {ver} is available. Download and install the update?") & Environment.NewLine & Environment.NewLine &
                L10n.T("L'app si chiuderà e si riaprirà dalla stessa cartella. I dispositivi e le chiavi salvati restano invariati.",
                       "The app will close and restart from the same folder. Your saved devices and keys will stay as they are.")
            If MessageBox.Show(Me, ask, L10n.T("Aggiornamento disponibile", "Update available"), MessageBoxButtons.YesNo,
                               MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
            accepted = True
            button.Text = L10n.T("Scarico...", "Downloading...")
            Dim target = PortableUpdate.CurrentPortablePath()
            If Not Await PortableUpdate.PrepareAndCloseAsync(Me, release, target,
                    Function() Not IsDisposed AndAlso _running Is Nothing AndAlso Enabled AndAlso WindowState <> FormWindowState.Minimized,
                    token) AndAlso Not IsDisposed AndAlso Not token.IsCancellationRequested Then
                AppendLog(L10n.T("Aggiornamento rinviato. Riprova quando l'app è inattiva.",
                                "Update deferred. Try again when the app is idle."), LogLevel.Information)
            End If

        Catch ex As OperationCanceledException When token.IsCancellationRequested
            ' A cancelled download does not touch the running executable.
        Catch
            If Not IsDisposed AndAlso (userInitiated OrElse accepted) Then
                MessageBox.Show(Me,
                    If(accepted, L10n.T("Aggiornamento non applicato. Puoi scaricare l'EXE da GitHub e sostituirlo manualmente.",
                                         "Update not applied. You can download the EXE from GitHub and replace it manually."),
                                 L10n.T("Impossibile controllare gli aggiornamenti su GitHub. Riprova più tardi.",
                                         "Could not check for updates on GitHub. Try again later.")),
                    "SmartShutdown", MessageBoxButtons.OK, MessageBoxIcon.Warning)
            End If
        Finally
            _checkingUpdate = False
            If Not IsDisposed AndAlso Not button.IsDisposed Then
                button.Text = normalText
                button.Enabled = True
            End If
        End Try
    End Function
End Class
