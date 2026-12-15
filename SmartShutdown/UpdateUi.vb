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
            Dim ask = L10n.T($"SmartShutdown {ver} è disponibile. Vuoi scaricare il nuovo EXE portatile?",
                            $"SmartShutdown {ver} is available. Download the new portable EXE?") & Environment.NewLine & Environment.NewLine &
                L10n.T("Il download non sostituisce né avvia l'app. I dispositivi e le chiavi salvati restano invariati.",
                       "Downloading does not replace or launch the app. Your saved devices and keys stay as they are.")
            If MessageBox.Show(Me, ask, L10n.T("Aggiornamento disponibile", "Update available"), MessageBoxButtons.YesNo,
                               MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
            Dim initial = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
            If Not Directory.Exists(initial) Then initial = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            Using picker As New SaveFileDialog With {
                .Title = L10n.T("Salva il nuovo SmartShutdown", "Save the new SmartShutdown"),
                .FileName = release.FileName, .InitialDirectory = initial, .DefaultExt = "exe",
                .Filter = L10n.T("Applicazione Windows|*.exe", "Windows application|*.exe"),
                .AddExtension = True, .CheckPathExists = True, .OverwritePrompt = False, .RestoreDirectory = True}
                If picker.ShowDialog(Me) <> DialogResult.OK Then Return
                If File.Exists(picker.FileName) OrElse Not String.Equals(Path.GetExtension(picker.FileName), ".exe", StringComparison.OrdinalIgnoreCase) Then
                    MessageBox.Show(Me, L10n.T("Scegli un nome .exe che non esiste già.", "Choose an .exe name that does not already exist."))
                    Return
                End If
                accepted = True
                button.Text = L10n.T("Scarico...", "Downloading...")
                Await SmartUpdates.DownloadAsync(release, picker.FileName, token)
                If IsDisposed OrElse token.IsCancellationRequested Then Return
                MessageBox.Show(Me, L10n.T("Download completato e verificato. Il nuovo EXE si trova qui:",
                                            "Download complete and verified. The new EXE is here:") & Environment.NewLine & picker.FileName,
                                "SmartShutdown", MessageBoxButtons.OK, MessageBoxIcon.Information)
            End Using
        Catch ex As OperationCanceledException When token.IsCancellationRequested
            ' The portable executable is not replaced when the window closes.
        Catch
            If Not IsDisposed AndAlso (userInitiated OrElse accepted) Then
                MessageBox.Show(Me,
                    If(accepted, L10n.T("Download non completato o non verificato. Nessun EXE è stato sostituito.",
                                         "The download could not be completed or verified. No executable was replaced."),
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
