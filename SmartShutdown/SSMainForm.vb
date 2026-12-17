Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Renci.SshNet

Partial Friend NotInheritable Class SSMainForm
    Inherits Form

    Private Shared ReadOnly Bg As Color = Color.FromArgb(15, 22, 30)
    Private Shared ReadOnly Surface As Color = Color.FromArgb(25, 36, 48)
    Private Shared ReadOnly Ink As Color = Color.FromArgb(235, 243, 249)
    Private Shared ReadOnly Muted As Color = Color.FromArgb(157, 176, 191)
    Private Shared ReadOnly Accent As Color = Color.FromArgb(106, 230, 190)
    Private Shared ReadOnly Danger As Color = Color.FromArgb(255, 151, 145)

    Private ReadOnly _store As SettingsStore
    Private ReadOnly _settings As AppSettings
    Private ReadOnly _cards As New ThemedCardList()
    Private ReadOnly _log As New RichTextBox()
    Private ReadOnly _selection As New HashSet(Of Guid)()
    Private ReadOnly _add As Button
    Private ReadOnly _start As Button
    Private ReadOnly _cancel As Button
    Private ReadOnly _status As New Label()
    Private _running As CancellationTokenSource
    Private _loadFailed As Boolean

    Public Sub New(Optional store As SettingsStore = Nothing, Optional monitor As DevicePresenceTracker = Nothing, Optional checkForUpdates As Boolean = False)
        _monitor = If(monitor, New DevicePresenceTracker())
        _store = If(store, New SettingsStore())
        Dim warning = ""
        Try
            _settings = _store.Load()
        Catch
            _settings = New AppSettings()
            _loadFailed = True
            warning = L10n.T("Impossibile leggere la configurazione. Il file originale non è stato modificato.", "Could not read the configuration. The original file was not changed.")
        End Try

        Text = "SmartShutdown"
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath)
        StartPosition = FormStartPosition.CenterScreen
        FormBorderStyle = FormBorderStyle.FixedSingle
        MaximizeBox = False
        SizeGripStyle = SizeGripStyle.Hide
        ClientSize = New Size(800, 615)
        BackColor = Bg
        ForeColor = Ink
        Font = New Font("Segoe UI", 10.0F)
        AutoScaleDimensions = New SizeF(96, 96)
        AutoScaleMode = AutoScaleMode.Dpi

        Dim layout = New TableLayoutPanel With {.Dock = DockStyle.Fill, .Padding = New Padding(18, 14, 18, 14), .ColumnCount = 1, .RowCount = 4}
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 100))
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 66))
        layout.RowStyles.Add(New RowStyle(SizeType.Percent, 34))
        layout.RowStyles.Add(New RowStyle(SizeType.Absolute, 52))
        Controls.Add(layout)

        Dim hero As New BrandPanel With {.Dock = DockStyle.Fill, .Margin = New Padding(0, 0, 0, 12)}
        Dim heroGrid As New TableLayoutPanel With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent, .Padding = New Padding(16, 5, 14, 4), .ColumnCount = 3, .RowCount = 2}
        heroGrid.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 66))
        heroGrid.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        heroGrid.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 120))
        heroGrid.RowStyles.Add(New RowStyle(SizeType.Percent, 62))
        heroGrid.RowStyles.Add(New RowStyle(SizeType.Percent, 38))
        Dim logo As New PictureBox With {.Dock = DockStyle.Fill, .Margin = New Padding(0, 7, 11, 7), .BackColor = Color.Transparent,
                                         .SizeMode = PictureBoxSizeMode.Zoom, .Image = BrandPanel.BannerMark}
        heroGrid.Controls.Add(logo, 0, 0)
        heroGrid.SetRowSpan(logo, 2)
        Dim title = Caption("SmartShutdown", 21, Ink)
        title.Name = "ProductTitle"
        title.TextAlign = ContentAlignment.BottomLeft
        title.AutoEllipsis = False
        title.BackColor = Color.Transparent
        heroGrid.Controls.Add(title, 1, 0)
        Dim subtitle = Caption(L10n.T("Spegni i tuoi dispositivi, in sicurezza.", "Shut down your devices safely."), 10, Color.FromArgb(179, 213, 204))
        subtitle.TextAlign = ContentAlignment.TopLeft
        subtitle.BackColor = Color.Transparent
        heroGrid.Controls.Add(subtitle, 1, 1)
        _add = MakeButton(L10n.T("+  Aggiungi", "+  Add"), True)
        _add.Dock = DockStyle.Fill
        _add.Margin = New Padding(6, 18, 0, 18)
        heroGrid.Controls.Add(_add, 2, 0)
        heroGrid.SetRowSpan(_add, 2)
        Dim fitAdd As Action = Sub()
                                   heroGrid.ColumnStyles(2).Width = Math.Max(LogicalToDeviceUnits(110),
                                       MeasureCaption(_add, _add.Text).Width + _add.Margin.Horizontal + LogicalToDeviceUnits(24))
                               End Sub
        AddHandler _add.FontChanged, Sub() fitAdd()
        AddHandler Shown, Sub() fitAdd()
        AddHandler _add.Click, Sub() EditDevice(Nothing)
        hero.Controls.Add(heroGrid)
        layout.Controls.Add(hero, 0, 0)

        Dim targets = SectionPanel(L10n.T("DISPOSITIVI", "DEVICES"))
        targets.Margin = New Padding(0, 0, 0, 10)
        _cards.Dock = DockStyle.Fill
        _cards.AutoScroll = True
        _cards.WrapContents = True
        _cards.Padding = New Padding(2, 0, 0, 0)
        _cards.Margin = New Padding(0)
        _cards.BackColor = Surface
        targets.Controls.Add(_cards.WrapWithTrack(), 0, 1)
        layout.Controls.Add(targets, 0, 1)
        AddHandler _cards.ClientSizeChanged, Sub() ResizeCards()

        Dim activity = SectionPanel(L10n.T("ATTIVITÀ", "ACTIVITY"))
        activity.Margin = New Padding(0)
        _log.Dock = DockStyle.Fill
        _log.BackColor = Color.FromArgb(12, 20, 27)
        _log.ForeColor = Ink
        _log.BorderStyle = BorderStyle.None
        _log.ReadOnly = True
        _log.TabStop = False
        _log.Font = New Font("Consolas", 10)
        _log.Margin = New Padding(0, 3, 0, 0)
        activity.Controls.Add(_log, 0, 1)
        layout.Controls.Add(activity, 0, 2)
        Dim oldHeading = activity.GetControlFromPosition(0, 0)
        activity.Controls.Remove(oldHeading)
        oldHeading.Dispose()
        Dim logToggle = MakeButton("")
        logToggle.Name = "ActivityToggle"
        logToggle.Dock = DockStyle.Fill
        logToggle.Margin = New Padding(0, 0, 0, 3)
        logToggle.Padding = New Padding(8, 2, 0, 2)
        logToggle.TextAlign = ContentAlignment.MiddleLeft
        Dim logExpanded = True
        Dim displayActivity As Action = Sub()
                                            logToggle.Text = If(logExpanded, ChrW(&H25BE), ChrW(&H25B8)) & "  " & L10n.T("ATTIVITÀ", "ACTIVITY")
                                            logToggle.AccessibleName = If(logExpanded, L10n.T("Nascondi registro attività", "Hide activity log"),
                                                                         L10n.T("Mostra registro attività", "Show activity log"))
                                            _log.Visible = logExpanded
                                            layout.RowStyles(2).SizeType = If(logExpanded, SizeType.Percent, SizeType.Absolute)
                                            Dim headerHeight = DashboardButtonHeight(logToggle)
                                            activity.RowStyles(0).Height = headerHeight
                                            layout.RowStyles(2).Height = If(logExpanded, 34, headerHeight + activity.Padding.Vertical)
                                        End Sub
        activity.Controls.Add(logToggle, 0, 0)
        AddHandler logToggle.Click, Sub()
                                        logExpanded = Not logExpanded
                                        displayActivity()
                                    End Sub
        AddHandler logToggle.FontChanged, Sub() displayActivity()
        displayActivity()

        Dim footer = New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 5, .RowCount = 1, .Padding = New Padding(0, 8, 0, 0)}
        footer.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        footer.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 47))
        footer.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 132))
        footer.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 100))
        footer.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 180))
        _status.Dock = DockStyle.Fill
        _status.TextAlign = ContentAlignment.MiddleLeft
        _status.ForeColor = Muted
        _status.Tag = Muted
        footer.Controls.Add(_status, 0, 0)
        _cancel = MakeButton(L10n.T("Annulla", "Cancel"))
        _start = MakeButton(L10n.T("Avvia spegnimento", "Start shutdown"), True)
        _cancel.Dock = DockStyle.Fill
        _start.Dock = DockStyle.Fill
        PlaceThemeButton(footer)
        Dim updateButton = PlaceUpdateButton(footer, checkForUpdates)
        footer.Controls.Add(_cancel, 3, 0)
        footer.Controls.Add(_start, 4, 0)
        AddHandler _start.Click, AddressOf StartShutdown
        AddHandler _cancel.Click, Sub()
                                      If _running IsNot Nothing Then _running.Cancel()
                                      _cancel.Enabled = False
                                  End Sub
        layout.Controls.Add(footer, 0, 3)
        Dim fitFooter As Action = Sub()
                                      Dim btns = {DirectCast(_themeButton, Button), updateButton, _cancel, _start}
                                      For i = 0 To btns.Length - 1
                                          Dim btn = btns(i)
                                          Dim widest = MeasureCaption(btn, btn.Text).Width
                                          If btn Is updateButton Then
                                              widest = Math.Max(widest, MeasureCaption(btn, L10n.T("Aggiornamenti", "Updates")).Width)
                                              widest = Math.Max(widest, MeasureCaption(btn, L10n.T("Scarico...", "Downloading...")).Width)
                                          End If
                                          footer.ColumnStyles(i + 1).Width = Math.Max(LogicalToDeviceUnits(If(i = 0, 43, 82)),
                                              widest + btn.Padding.Horizontal + btn.Margin.Horizontal + LogicalToDeviceUnits(25))
                                      Next
                                      layout.RowStyles(3).Height = Math.Max(LogicalToDeviceUnits(47), btns.Max(Function(b) DashboardButtonHeight(b)) + footer.Padding.Vertical)
                                  End Sub
        For Each btn In {updateButton, _cancel, _start}
            AddHandler btn.FontChanged, Sub() fitFooter()
        Next
        AddHandler Shown, Sub()
                              fitFooter()
                              displayActivity()
                              ResizeCards()
                          End Sub
        AddHandler DpiChanged, Sub()
                                   BeginInvoke(New Action(Sub()
                                                              fitFooter()
                                                              displayActivity()
                                                              ResizeCards()
                                                          End Sub))
                               End Sub
        fitFooter()
        AddHandler FormClosing, Sub(sender, args)
                                    If _running Is Nothing Then Return
                                    args.Cancel = True
                                    AppendLog(L10n.T("Annulla e attendi la fine del controllo prima di chiudere.", "Cancel and wait for the current operation before closing."), LogLevel.Warning)
                                End Sub
        RenderCards()
        BeginThemeTracking()
        BeginPresenceTracking()
        If warning <> "" Then AppendLog(warning, LogLevel.Error)
        If warning = "" Then AppendLog(L10n.T("Pronto. Seleziona i dispositivi da spegnere.", "Ready. Select the devices to shut down."), LogLevel.Information)
    End Sub

    Private Shared Function MeasureCaption(button As Button, caption As String) As Size
        Return TextRenderer.MeasureText(caption, button.Font, Size.Empty,
                                        TextFormatFlags.SingleLine Or TextFormatFlags.NoPrefix)
    End Function

    Private Function DashboardButtonHeight(button As Button) As Integer
        Return Math.Max(LogicalToDeviceUnits(31), MeasureCaption(button, "Àg").Height +
                        button.Padding.Vertical + button.Margin.Vertical + LogicalToDeviceUnits(12))
    End Function

    Private Function SectionPanel(title As String) As TableLayoutPanel
        Dim pane As New TableLayoutPanel With {.Name = "SurfacePanel", .Dock = DockStyle.Fill, .BackColor = Surface, .Padding = New Padding(11, 4, 10, 9), .ColumnCount = 1, .RowCount = 2}
        pane.RowStyles.Add(New RowStyle(SizeType.Absolute, 29))
        pane.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        pane.Controls.Add(Caption(title, 9, Muted), 0, 0)
        AddHandler pane.Paint,
            Sub(sender, args)
                Using p As New Pen(If(_lightPalette, Color.FromArgb(162, 190, 182), Color.FromArgb(54, 74, 83)))
                    args.Graphics.DrawRectangle(p, 0, 0, pane.Width - 1, pane.Height - 1)
                End Using
            End Sub
        Return pane
    End Function

    Private Shared Function Caption(value As String, size As Single, tint As Color) As Label
        Return New Label With {.Text = value, .Dock = DockStyle.Fill, .TextAlign = ContentAlignment.MiddleLeft,
                               .Font = New Font("Segoe UI", size, If(size >= 13, FontStyle.Bold, FontStyle.Regular)),
                               .ForeColor = tint, .Tag = tint, .AutoEllipsis = True, .Margin = New Padding(0)}
    End Function

    Private Shared Function MakeButton(value As String, Optional primary As Boolean = False) As Button
        Dim b As New Button With {.Text = value, .Tag = primary, .FlatStyle = FlatStyle.Flat, .BackColor = If(primary, Accent, Color.FromArgb(39, 55, 70)),
                                  .ForeColor = If(primary, Bg, Ink), .UseVisualStyleBackColor = False,
                                  .AutoSize = False, .Height = 34, .Width = 100, .Cursor = Cursors.Hand}
        b.FlatAppearance.BorderSize = If(primary, 0, 1)
        b.FlatAppearance.BorderColor = Color.FromArgb(72, 101, 112)
        b.FlatAppearance.MouseOverBackColor = If(primary, Color.FromArgb(140, 242, 211), Color.FromArgb(53, 78, 91))
        b.FlatAppearance.MouseDownBackColor = If(primary, Color.FromArgb(78, 192, 166), Color.FromArgb(28, 50, 62))
        Return b
    End Function

    Private Sub RenderCards()
        _cards.SuspendLayout()
        Dim position = _cards.VerticalScroll.Value
        For Each control In _cards.Controls.Cast(Of Control)().ToArray()
            For Each picture In control.Controls.OfType(Of PictureBox)()
                picture.Image?.Dispose()
            Next
            control.Dispose()
        Next
        _cards.Controls.Clear()
        If _settings.Devices.Count = 0 Then
            Dim empty = Caption(L10n.T("Nessun dispositivo. Usa Add per iniziare.", "No devices. Use Add to get started."), 12, Muted)
            empty.Dock = DockStyle.None
            empty.Width = 430
            empty.Height = 45
            _cards.Controls.Add(empty)
        End If
        For Each device In _settings.Devices
            _cards.Controls.Add(BuildCard(device))
        Next
        For Each control As Control In _cards.Controls
            StyleTree(control)
        Next
        _cards.ResumeLayout()
        ResizeCards()
        If position > 0 Then _cards.AutoScrollPosition = New Point(0, position)
        _cards.RefreshTrack()
        SyncPresence()
    End Sub

    Private _resizingCards As Boolean

    Private Sub ResizeCards()
        If _resizingCards Then Return
        Dim usable = _cards.ClientSize.Width - _cards.Padding.Horizontal
        If usable <= 0 Then Return
        _resizingCards = True
        Try
            Dim items = _cards.Controls.OfType(Of GlassCard)().ToArray()
            For pass = 1 To 2
                usable = Math.Max(1, _cards.ClientSize.Width - _cards.Padding.Horizontal)
                Dim two = usable >= LogicalToDeviceUnits(580)
                Dim gap = LogicalToDeviceUnits(10)
                Dim leftWidth = If(two, (usable - gap) \ 2, usable)
                _cards.SuspendLayout()
                Try
                    For i = 0 To items.Length - 1
                        Dim leading = two AndAlso i Mod 2 = 0
                        items(i).Margin = New Padding(0, 0, If(leading, gap, 0), gap)
                        items(i).Width = If(two AndAlso Not leading, usable - leftWidth - gap, leftWidth)
                    Next
                Finally
                    _cards.ResumeLayout(True)
                End Try
                If usable = _cards.ClientSize.Width - _cards.Padding.Horizontal Then Exit For
            Next
        Finally
            _resizingCards = False
        End Try
    End Sub

    Private Function BuildCard(device As DeviceDefinition) As Control
        Dim card As New GlassCard With {
            .Height = LogicalToDeviceUnits(111), .Width = LogicalToDeviceUnits(370),
            .Margin = New Padding(0, 0, LogicalToDeviceUnits(9), LogicalToDeviceUnits(9)),
            .Padding = New Padding(LogicalToDeviceUnits(9), LogicalToDeviceUnits(7), LogicalToDeviceUnits(8), LogicalToDeviceUnits(5)),
            .AccessibleName = device.DisplayName, .ColumnCount = 5, .RowCount = 4
        }
        card.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(50)))
        card.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        ' Use the buffered card itself behind the buttons. A transparent nested
        ' panel repainted the empty strip below them as a separate surface.
        Dim actionWidth = LogicalToDeviceUnits(82)
        Dim regularWidth = actionWidth \ 3
        For column = 0 To 2
            card.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, If(column = 2, actionWidth - regularWidth * 2, regularWidth)))
        Next
        card.RowStyles.Add(New RowStyle(SizeType.Percent, 29))
        card.RowStyles.Add(New RowStyle(SizeType.Percent, 22))
        card.RowStyles.Add(New RowStyle(SizeType.Percent, 21))
        card.RowStyles.Add(New RowStyle(SizeType.Percent, 28))
        Dim tip As New ToolTip()
        AddHandler card.Disposed, Sub() tip.Dispose()
        Dim profile = FindProfile(device.ProfileId)
        Dim endpoint = If(IsLocal(device), L10n.T("Windows · PC locale", "Windows · Local PC"), $"{profile.Label}  ·  {device.UserName}@{device.Host}:{device.Port}")
        Dim hasLogin = Not IsLocal(device) AndAlso SettingsStore.HasSshCredential(device)
        Dim badge = If(IsLocal(device), L10n.T("Si spegne per ultimo se i remoti riescono", "Shuts down last if all remote devices succeed"),
                       If(Not hasLogin, L10n.T("Configura l'accesso SSH", "Set up SSH credentials"),
                          If(device.HostKeyFingerprint = "", L10n.T("Verifica l’impronta SSH", "Verify the SSH fingerprint"), L10n.T("SSH configurato", "SSH configured"))))
        card.SetContent(IconImage(device), device.DisplayName, endpoint, badge, IsLocal(device) OrElse hasLogin)
        tip.SetToolTip(card, device.DisplayName & Environment.NewLine & endpoint)

        card.SetSelected(_selection.Contains(device.Id))
        card.SetSelectionAvailable(PresenceFor(device) = DevicePresence.Online)
        AddHandler card.SelectionToggled,
            Sub()
                If _running IsNot Nothing OrElse _loadFailed OrElse PresenceFor(device) <> DevicePresence.Online Then Return
                If Not _selection.Remove(device.Id) Then _selection.Add(device.Id)
                card.SetSelected(_selection.Contains(device.Id))
                UpdateButtons()
            End Sub
        card.Tag = device.Id
        card.Name = "order_" & device.Id.ToString("N")

        Dim remove As New CardActionButton(CardActionKind.Remove)
        Dim edit As New CardActionButton(CardActionKind.Edit)
        Dim ssh As New CardActionButton(CardActionKind.Ssh)
        For Each entry In {remove, edit, ssh}
            entry.Anchor = AnchorStyles.Top Or AnchorStyles.Left Or AnchorStyles.Right
            entry.Height = LogicalToDeviceUnits(21)

            entry.Margin = New Padding(2, 0, 0, 0)
        Next
        remove.AccessibleName = L10n.T("Elimina ", "Remove ") & device.DisplayName
        edit.AccessibleName = L10n.T("Modifica ", "Edit ") & device.DisplayName
        ssh.AccessibleName = L10n.T("Chiave SSH di ", "SSH key for ") & device.DisplayName
        tip.SetToolTip(remove, L10n.T("Elimina", "Remove"))
        tip.SetToolTip(edit, L10n.T("Modifica", "Edit"))
        tip.SetToolTip(ssh, L10n.T("Chiave SSH e passphrase", "SSH key and passphrase"))
        AddHandler remove.Click, Sub() RemoveDevice(device)
        AddHandler edit.Click, Sub() EditDevice(device)
        AddHandler ssh.Click, Sub() EditSecrets(device)
        If Not IsLocal(device) Then card.Controls.Add(ssh, 2, 0)
        card.Controls.Add(edit, 3, 0)
        card.Controls.Add(remove, 4, 0)
        card.ConnectHover()
        DeviceReorder.BindCard(card, _cards, AddressOf MoveDevice)
        Return card
    End Function


    Private Shared Function IconImage(device As DeviceDefinition) As Image
        If device.IconPng IsNot Nothing Then
            Try
                Using stream As New MemoryStream(device.IconPng, False), preview = Image.FromStream(stream)
                    Return New Bitmap(preview)
                End Using
            Catch ex As ArgumentException
            End Try
        End If
        Dim bmp As New Bitmap(72, 72)
        Using g = Graphics.FromImage(bmp), fill As New SolidBrush(Color.FromArgb(39, 64, 74)), inkBrush As New SolidBrush(Accent),
              format As New StringFormat With {.Alignment = StringAlignment.Center, .LineAlignment = StringAlignment.Center},
              font As New Font("Segoe UI", 24, FontStyle.Bold)
            g.FillEllipse(fill, 2, 2, 68, 68)
            Dim letter = If(IsLocal(device), "W", If(device.ProfileId = DeviceCatalog.Asustor, "A", If(device.ProfileId = DeviceCatalog.Debian, "D", "O")))
            g.DrawString(letter, font, inkBrush, New RectangleF(0, 0, 72, 72), format)
        End Using
        Return bmp
    End Function

    Private Sub UpdateButtons()
        _status.Text = If(_loadFailed, L10n.T("Configurazione non leggibile", "Configuration unreadable"), If(_running Is Nothing, L10n.T($"{_selection.Count} selezionati", $"{_selection.Count} selected"), L10n.T("Spegnimento in corso…", "Shutting down…")))
        _add.Enabled = _running Is Nothing AndAlso Not _loadFailed
        _cards.Enabled = _running Is Nothing AndAlso Not _loadFailed
        _start.Enabled = _running Is Nothing AndAlso Not _loadFailed AndAlso _selection.Count > 0
        _cancel.Enabled = _running IsNot Nothing AndAlso Not _running.IsCancellationRequested
    End Sub

    Private Sub MoveDevice(source As Guid, target As Guid?, after As Boolean)
        If _running IsNot Nothing OrElse _loadFailed Then Return
        Dim reordered = DeviceReorder.Reordered(_settings.Devices, source, target, after)
        If reordered.Select(Function(d) d.Id).SequenceEqual(_settings.Devices.Select(Function(d) d.Id)) Then Return
        Commit(reordered)
        Dim grip = _cards.Controls.Find("order_" & source.ToString("N"), True).FirstOrDefault()
        If grip IsNot Nothing Then grip.Focus()
    End Sub

    Private Sub Commit(devices As List(Of DeviceDefinition))
        Try
            Dim staged As New AppSettings With {.Devices = devices, .ThemeMode = _settings.ThemeMode}
            _store.Save(staged)
            _settings.Devices = devices
            _selection.IntersectWith(devices.Select(Function(d) d.Id))
            RenderCards()
            PollPresence()
        Catch
            MessageBox.Show(Me, L10n.T("Impossibile salvare la configurazione. Nessuna modifica applicata.", "Could not save the configuration. No changes were applied."), "SmartShutdown",
                            MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub RemoveDevice(device As DeviceDefinition)
        If MessageBox.Show(Me, L10n.T($"Rimuovere «{device.DisplayName}» e le credenziali salvate da SmartShutdown?", $"Remove {device.DisplayName} and its saved credentials from SmartShutdown?"),
                           L10n.T("Rimuovi dispositivo", "Remove device"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
        Commit(_settings.Devices.Where(Function(d) d.Id <> device.Id).ToList())
    End Sub

    Private Sub StoreDevice(original As DeviceDefinition, updated As DeviceDefinition)
        Dim all = _settings.Devices.ToList()
        If original Is Nothing Then
            all.Add(updated)
        Else
            all(all.FindIndex(Function(d) d.Id = original.Id)) = updated
        End If
        Commit(all)
    End Sub

    Private Shared Function NewDialog(title As String, Optional height As Integer = 360) As Form
        Return New Form With {.Text = title, .ClientSize = New Size(550, height), .FormBorderStyle = FormBorderStyle.FixedDialog,
                              .MaximizeBox = False, .MinimizeBox = False, .ShowInTaskbar = False, .StartPosition = FormStartPosition.CenterParent,
                              .BackColor = Bg, .ForeColor = Ink, .Font = New Font("Segoe UI", 10), .AutoScaleDimensions = New SizeF(96, 96), .AutoScaleMode = AutoScaleMode.Dpi}
    End Function

    Private Shared Function Fields(dialog As Form) As TableLayoutPanel
        Dim panel As New TableLayoutPanel With {.Dock = DockStyle.Fill, .Padding = New Padding(20, 17, 20, 14), .ColumnCount = 2, .AutoScroll = True, .GrowStyle = TableLayoutPanelGrowStyle.AddRows}
        panel.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 132))
        panel.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        dialog.Controls.Add(panel)
        Return panel
    End Function

    Private Shared Function Row(panel As TableLayoutPanel, label As String, field As Control, Optional height As Integer = 41, Optional uniform As Boolean = False) As Integer
        Dim index = panel.RowCount
        panel.RowCount += 1
        panel.RowStyles.Add(If(uniform, New RowStyle(SizeType.AutoSize), New RowStyle(SizeType.Absolute, height)))
        Dim title = Caption(label, 9.5F, Muted)
        If uniform Then title.Margin = New Padding(0, 0, 0, 7)
        panel.Controls.Add(title, 0, index)
        Dim surface As Control = If(TypeOf field Is TextBox, New DialogInputFrame(DirectCast(field, TextBox)), field)
        surface.Anchor = AnchorStyles.Left Or AnchorStyles.Right
        surface.Margin = If(uniform, New Padding(0, 0, 0, 7), New Padding(0))
        If label <> "" Then field.AccessibleName = label
        panel.Controls.Add(surface, 1, index)
        Return index
    End Function

    Private Shared Function Input(value As String, limit As Integer) As TextBox
        Return New TextBox With {.Text = value, .MaxLength = limit, .BackColor = Surface, .ForeColor = Ink, .BorderStyle = BorderStyle.FixedSingle}
    End Function

    Private Shared Function DialogButton(value As String, Optional primary As Boolean = False) As Button
        Dim b = MakeButton(value, primary)
        b.MinimumSize = New Size(94, 34)
        b.AutoSize = True
        b.AutoSizeMode = AutoSizeMode.GrowAndShrink
        b.Padding = New Padding(9, 0, 9, 0)
        b.Margin = New Padding(0, 0, 7, 0)
        Return b
    End Function

    Private Shared Sub Buttons(dialog As Form, fieldsPanel As TableLayoutPanel, save As Button, Optional uniform As Boolean = False)
        Dim cancel = DialogButton(L10n.T("Annulla", "Cancel"))
        cancel.DialogResult = DialogResult.Cancel
        Dim actions As New FlowLayoutPanel With {.FlowDirection = FlowDirection.RightToLeft, .WrapContents = False, .Height = 34}
        save.Margin = New Padding(0)
        actions.Controls.Add(save)
        actions.Controls.Add(cancel)
        Row(fieldsPanel, "", actions, 50, uniform)
        dialog.AcceptButton = save
        dialog.CancelButton = cancel
    End Sub

    Private NotInheritable Class PasswordEditor
        Public Property Entry As TextBox
        Public Property RowControl As Control
        Public Property ClearRequested As Boolean
        Public ReadOnly Property Changed As Boolean
            Get
                Return ClearRequested OrElse Entry.TextLength > 0
            End Get
        End Property
        Public Function Value(previous As String) As String
            If ClearRequested Then Return ""
            Return If(Entry.TextLength = 0, previous, Entry.Text)
        End Function
    End Class

    Private Shared Function OptionalPassword(label As String, saved As Boolean) As PasswordEditor
        Dim field = Input("", 1024)
        field.AccessibleName = label
        field.UseSystemPasswordChar = True
        field.PlaceholderText = If(saved, L10n.T("Salvata (vuoto = mantieni)", "Saved (blank = keep)"),
                                       L10n.T("Facoltativa", "Optional"))
        Dim frame As New DialogInputFrame(field) With {.Dock = DockStyle.Fill}
        Dim editor As New PasswordEditor With {.Entry = field, .RowControl = frame}
        If Not saved Then Return editor
        Dim clear = DialogButton(L10n.T("Rimuovi", "Remove"))
        clear.AccessibleName = L10n.T("Rimuovi ", "Remove ") & label
        clear.Height = 34
        clear.Dock = DockStyle.Fill
        clear.Margin = New Padding(8, 0, 0, 0)
        Dim row As New TableLayoutPanel With {.ColumnCount = 2, .RowCount = 1, .Height = 34}
        row.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        row.ColumnStyles.Add(New ColumnStyle(SizeType.AutoSize))
        row.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
        row.Controls.Add(frame, 0, 0)
        row.Controls.Add(clear, 1, 0)
        editor.RowControl = row
        AddHandler clear.Click, Sub()
                                    field.Clear()
                                    editor.ClearRequested = True
                                    field.PlaceholderText = L10n.T("Verrà rimossa", "Will be removed")
                                    clear.Enabled = False
                                End Sub
        AddHandler field.TextChanged, Sub()
                                          If field.TextLength > 0 Then
                                              editor.ClearRequested = False
                                              clear.Enabled = True
                                              field.PlaceholderText = L10n.T("Salvata (vuoto = mantieni)", "Saved (blank = keep)")
                                          End If
                                      End Sub
        Return editor
    End Function

    Private Sub EditDevice(original As DeviceDefinition)
        Dim draft = If(original Is Nothing, New DeviceDefinition With {.ProfileId = DeviceCatalog.Debian, .UserName = "root"}, original.Copy())
        Using dialog = NewDialog(If(original Is Nothing, L10n.T("Aggiungi dispositivo", "Add device"), L10n.T("Modifica dispositivo", "Edit device")))
            Dim panel = Fields(dialog)
            Dim kind As New DialogProfilePicker With {.BackColor = Surface, .ForeColor = Ink}
            For Each profile In Profiles
                If profile.Id <> DeviceCatalog.Windows OrElse IsLocal(draft) OrElse Not _settings.Devices.Any(Function(d) IsLocal(d)) Then
                    kind.Items.Add(profile)
                End If
            Next
            kind.SelectedItem = FindProfile(draft.ProfileId)
            If kind.SelectedIndex < 0 Then kind.SelectedIndex = 0
            Dim name = Input(draft.DisplayName, 64)
            Dim address = Input(draft.Host, 253)
            Dim port = Input(Math.Clamp(draft.Port, 1, 65535).ToString(Globalization.CultureInfo.InvariantCulture), 5)
            AddHandler port.KeyPress, Sub(sender, args)
                                          If Not Char.IsControl(args.KeyChar) AndAlso (args.KeyChar < "0"c OrElse args.KeyChar > "9"c) Then args.Handled = True
                                      End Sub
            Dim user = Input(draft.UserName, 64)
            Dim savedSsh = False
            Dim savedSudo = False
            Dim passwordsUnreadable = False
            If original IsNot Nothing AndAlso original.PasswordBlob IsNot Nothing Then
                Try
                    Dim info = SettingsStore.UnprotectPasswords(original)
                    savedSsh = info.SshPassword.Length <> 0
                    savedSudo = info.SudoPassword.Length <> 0
                    info.SshPassword = ""
                    info.SudoPassword = ""
                Catch ex As Exception When TypeOf ex Is CryptographicException OrElse TypeOf ex Is IO.InvalidDataException OrElse TypeOf ex Is System.Text.Json.JsonException
                    passwordsUnreadable = True
                    savedSsh = True
                    savedSudo = True
                End Try
            End If
            Dim ssh = OptionalPassword(L10n.T("Password SSH", "SSH password"), savedSsh)
            Dim sudo = OptionalPassword(L10n.T("Password sudo", "Sudo password"), savedSudo)
            Dim passwordHelp = Caption(If(passwordsUnreadable,
                L10n.T("Credenziali illeggibili: sostituisci o rimuovi entrambe.", "Unreadable credentials: replace or remove both."),
                If(draft.CredentialBlob IsNot Nothing,
                L10n.T("La chiave SSH ha la precedenza sulla password SSH.", "The saved key takes priority over the SSH password."),
                L10n.T("SSH per l'accesso; sudo solo per lo spegnimento.", "SSH for sign-in; sudo only for shutdown."))), 9, Muted)
            passwordHelp.Height = 27
            Dim iconButton = DialogButton(If(draft.IconPng Is Nothing, L10n.T("Scegli icona…", "Choose icon…"), L10n.T("Cambia icona…", "Change icon…")))
            Dim clearIcon = DialogButton(L10n.T("Predefinita", "Default"))
            Dim icons As New FlowLayoutPanel With {.Height = 34, .WrapContents = False}
            icons.Controls.Add(iconButton)
            icons.Controls.Add(clearIcon)
            Row(panel, L10n.T("Tipo", "Type"), kind, uniform:=True)
            Row(panel, L10n.T("Nome", "Name"), name, uniform:=True)
            Dim addressRow = Row(panel, "Host / IP", address, uniform:=True)
            Dim portRow = Row(panel, L10n.T("Porta SSH", "SSH port"), port, uniform:=True)
            Dim userRow = Row(panel, L10n.T("Utente SSH", "SSH user"), user, uniform:=True)
            Dim sshRow = Row(panel, L10n.T("Password SSH", "SSH password"), ssh.RowControl, uniform:=True)
            Dim sudoRow = Row(panel, L10n.T("Password sudo", "Sudo password"), sudo.RowControl, uniform:=True)
            Dim passwordHelpRow = Row(panel, "", passwordHelp, uniform:=True)
            Dim groupField = Input(If(draft.ShutdownGroup >= 1 AndAlso draft.ShutdownGroup <= 99,
                                      draft.ShutdownGroup.ToString(Globalization.CultureInfo.InvariantCulture), ""), 2)
            Dim groupRow = Row(panel, L10n.T("Gruppo", "Shutdown group"), groupField, uniform:=True)
            Dim groupHint = Caption(L10n.T("1–99. Stesso gruppo = spegnimento in parallelo.", "1–99. Devices in the same group shut down together."), 9, Muted)
            groupHint.Height = 27
            Dim groupHelpRow = Row(panel, "", groupHint, uniform:=True)
            Row(panel, L10n.T("Icona", "Icon"), icons, uniform:=True)
            Dim updateMode As Action = Sub()
                                           Dim local = DirectCast(kind.SelectedItem, DeviceProfile).Id = DeviceCatalog.Windows
                                           panel.SuspendLayout()
                                           For Each fieldRow In {addressRow, portRow, userRow, sshRow, sudoRow, passwordHelpRow, groupRow, groupHelpRow}
                                               panel.GetControlFromPosition(0, fieldRow).Visible = Not local
                                               panel.GetControlFromPosition(1, fieldRow).Visible = Not local
                                           Next
                                           Dim gateway = kind.SelectedItem.Id = DeviceCatalog.Opnsense
                                           groupField.PlaceholderText = If(gateway,
                                               L10n.T("Auto: dopo gli altri host", "Auto: after other hosts"),
                                               L10n.T("Auto: gruppo 1", "Auto: group 1"))
                                           panel.ResumeLayout(True)
                                           Dim size = dialog.ClientSize
                                           size.Height = dialog.LogicalToDeviceUnits(If(local, 210, 505))
                                           dialog.ClientSize = size
                                       End Sub
            Dim previousDefault As String = "root"
            AddHandler kind.SelectedIndexChanged, Sub()
                                                      If original Is Nothing Then
                                                          Dim nextDefault = If(kind.SelectedItem.Id = DeviceCatalog.Asustor, "", "root")
                                                          If user.Text = previousDefault Then user.Text = nextDefault
                                                          previousDefault = nextDefault
                                                      End If
                                                      updateMode()
                                                  End Sub
            AddHandler dialog.Load, Sub() updateMode()
            AddHandler clearIcon.Click, Sub()
                                            draft.IconPng = Nothing
                                            iconButton.Text = L10n.T("Scegli icona…", "Choose icon…")
                                        End Sub
            AddHandler iconButton.Click, Sub()
                                             Using picker As New OpenFileDialog With {.Filter = L10n.T("Icone e immagini|*.ico;*.png;*.jpg;*.jpeg;*.bmp", "Icons and images|*.ico;*.png;*.jpg;*.jpeg;*.bmp")}
                                                 If picker.ShowDialog(dialog) <> DialogResult.OK Then Return
                                                 Try
                                                     draft.IconPng = ImportIcon(picker.FileName)
                                                     iconButton.Text = L10n.T("Icona scelta", "Icon selected")
                                                 Catch
                                                     MessageBox.Show(dialog, L10n.T("Immagine non valida o troppo grande (massimo 2 MB).", "Invalid image or file larger than 2 MB."))
                                                 End Try
                                             End Using
                                         End Sub
            Dim save = DialogButton(L10n.T("Salva", "Save"), True)
            Buttons(dialog, panel, save, uniform:=True)
            AddHandler save.Click, Sub()
                                       draft.ProfileId = DirectCast(kind.SelectedItem, DeviceProfile).Id
                                       Dim groupValue As Integer
                                       If Not IsLocal(draft) AndAlso groupField.Text.Trim() <> "" AndAlso
                                           (Not Integer.TryParse(groupField.Text.Trim(), Globalization.NumberStyles.None,
                                            Globalization.CultureInfo.InvariantCulture, groupValue) OrElse groupValue < 1 OrElse groupValue > 99) Then
                                           MessageBox.Show(dialog, L10n.T("Lascia vuoto per Auto, oppure inserisci un gruppo da 1 a 99.", "Leave blank for Auto or enter a group from 1 to 99."))
                                           groupField.Focus()
                                           Return
                                       End If
                                       draft.ShutdownGroup = If(IsLocal(draft), 0, groupValue)
                                       draft.DisplayName = name.Text.Trim()
                                       draft.Host = If(IsLocal(draft), "", address.Text.Trim())
                                       Dim portValue As Integer
                                       If Not IsLocal(draft) AndAlso (Not Integer.TryParse(port.Text.Trim(), Globalization.NumberStyles.None,
                                           Globalization.CultureInfo.InvariantCulture, portValue) OrElse portValue < 1 OrElse portValue > 65535) Then
                                           MessageBox.Show(dialog, L10n.T("Inserisci una porta SSH tra 1 e 65535.", "Enter an SSH port between 1 and 65535."))
                                           port.Focus()
                                           Return
                                       End If
                                       draft.Port = If(IsLocal(draft), 22, portValue)
                                       draft.UserName = If(IsLocal(draft), "", user.Text.Trim())
                                       If draft.DisplayName = "" OrElse (Not IsLocal(draft) AndAlso
                                           (Uri.CheckHostName(draft.Host) = UriHostNameType.Unknown OrElse draft.UserName = "" OrElse draft.UserName.Any(AddressOf Char.IsWhiteSpace))) Then
                                           MessageBox.Show(dialog, L10n.T("Inserisci nome, indirizzo valido e utente SSH.", "Enter a name, valid address and SSH user."))
                                           Return
                                       End If
                                       If Not IsLocal(draft) AndAlso _settings.Devices.Any(
                                           Function(d) d.Id <> draft.Id AndAlso Not IsLocal(d) AndAlso d.Port = draft.Port AndAlso
                                           String.Equals(d.Host, draft.Host, StringComparison.OrdinalIgnoreCase)) Then
                                           MessageBox.Show(dialog, L10n.T("Esiste già un dispositivo con questo indirizzo e porta.", "A device with this address and port already exists."))
                                           Return
                                       End If
                                       If IsLocal(draft) Then
                                           draft.CredentialBlob = Nothing
                                           draft.PasswordBlob = Nothing
                                           draft.HostKeyFingerprint = ""
                                       Else
                                           Dim endpointChanged = original IsNot Nothing AndAlso
                                               (Not String.Equals(original.Host, draft.Host, StringComparison.OrdinalIgnoreCase) OrElse original.Port <> draft.Port)
                                           Dim identityChanged = endpointChanged OrElse (original IsNot Nothing AndAlso original.UserName <> draft.UserName)
                                           If endpointChanged Then draft.HostKeyFingerprint = ""
                                           If Not SettingsStore.ValidPassword(ssh.Entry.Text) OrElse Not SettingsStore.ValidPassword(sudo.Entry.Text) Then
                                               MessageBox.Show(dialog, L10n.T("Le password non possono contenere ritorni a capo o caratteri nulli.", "Passwords cannot contain line breaks or null characters."))
                                               Return
                                           End If
                                           If identityChanged AndAlso original.PasswordBlob IsNot Nothing AndAlso
                                               (Not ssh.Changed OrElse Not sudo.Changed) AndAlso
                                               MessageBox.Show(dialog, L10n.T("Hai cambiato indirizzo, porta o utente. Le password precedenti che non hai reinserito saranno rimosse. Continuare?",
                                                                             "You changed the address, port or user. Saved passwords you did not re-enter will be removed. Continue?"),
                                                               "SmartShutdown", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
                                           If identityChanged OrElse ssh.Changed OrElse sudo.Changed Then
                                               Dim previous As New StoredPasswords()
                                               Try
                                                   If Not identityChanged AndAlso original IsNot Nothing AndAlso Not (ssh.Changed AndAlso sudo.Changed) Then
                                                       previous = SettingsStore.UnprotectPasswords(original)
                                                   End If
                                                   previous.SshPassword = ssh.Value(previous.SshPassword)
                                                   previous.SudoPassword = sudo.Value(previous.SudoPassword)
                                                   draft.PasswordBlob = SettingsStore.ProtectPasswords(draft, previous)
                                               Catch
                                                   MessageBox.Show(dialog, L10n.T("Impossibile salvare le password. Se quelle precedenti non sono leggibili, sostituiscile o rimuovile entrambe.",
                                                                                 "Could not save passwords. If the previous ones cannot be read, replace or remove both."))
                                                   Return
                                               Finally
                                                   previous.SshPassword = ""
                                                   previous.SudoPassword = ""
                                               End Try
                                           End If
                                       End If
                                       dialog.DialogResult = DialogResult.OK
                                   End Sub
            Try
                ShowThemedDialog(dialog)
                If dialog.ShowDialog(Me) = DialogResult.OK Then StoreDevice(original, draft)
            Finally
                ssh.Entry.Clear()
                sudo.Entry.Clear()
            End Try
        End Using
    End Sub

    Private Shared Function ImportIcon(path As String) As Byte()
        If New FileInfo(path).Length > 2097152 Then Throw New InvalidDataException()
        Using stream = File.OpenRead(path)
            If PathHasIconExtension(path) Then
                Using ico As New Icon(stream), bitmap = ico.ToBitmap()
                    Return ScaleIcon(bitmap)
                End Using
            End If
            Using picture = Image.FromStream(stream, False, True)
                Return ScaleIcon(picture)
            End Using
        End Using
    End Function

    Private Shared Function PathHasIconExtension(path As String) As Boolean
        Return String.Equals(IO.Path.GetExtension(path), ".ico", StringComparison.OrdinalIgnoreCase)
    End Function

    Private Shared Function ScaleIcon(image As Image) As Byte()
        If image.Width > 2048 OrElse image.Height > 2048 Then Throw New InvalidDataException()
        Dim scale = 96.0 / Math.Max(image.Width, image.Height)
        Using bitmap As New Bitmap(Math.Max(1, CInt(image.Width * scale)), Math.Max(1, CInt(image.Height * scale))),
              g = Graphics.FromImage(bitmap), stream As New MemoryStream()
            g.InterpolationMode = Drawing2D.InterpolationMode.HighQualityBicubic
            g.DrawImage(image, 0, 0, bitmap.Width, bitmap.Height)
            bitmap.Save(stream, ImageFormat.Png)
            Return stream.ToArray()
        End Using
    End Function

    Private Sub EditSecrets(device As DeviceDefinition)
        If IsLocal(device) Then Return
        Using dialog = NewDialog("SSH · " & device.DisplayName, 380)
            Dim panel = Fields(dialog)
            Dim pass = Input("", 1024)
            pass.UseSystemPasswordChar = True
            Dim pin = Input(If(device.HostKeyFingerprint = "", "", "SHA256:" & device.HostKeyFingerprint), 100)
            Dim replacePass As New CheckBox With {.Text = L10n.T("Sostituisci passphrase (vuota = rimuovi)", "Replace passphrase (leave blank to remove)"), .AutoSize = True, .ForeColor = Ink}
            Dim fileButton = DialogButton(L10n.T("Importa…", "Import…"))
            Dim forget = DialogButton(L10n.T("Rimuovi", "Remove"))
            Dim keyStatus = Caption(If(device.CredentialBlob Is Nothing, L10n.T("Nessuna chiave", "No key"), L10n.T("Chiave salvata", "Key saved")), 9, Muted)
            keyStatus.AutoSize = False
            keyStatus.Dock = DockStyle.Fill
            keyStatus.Margin = New Padding(0)
            Dim controls As New TableLayoutPanel With {.ColumnCount = 3, .RowCount = 1, .Height = 38}
            controls.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
            controls.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 103))
            controls.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 103))
            controls.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            For Each button In {fileButton, forget}
                button.AutoSize = False
                button.MinimumSize = Size.Empty
                button.Dock = DockStyle.Fill
                button.Margin = New Padding(0, 0, 8, 0)
            Next
            controls.Controls.Add(fileButton, 0, 0)
            controls.Controls.Add(forget, 1, 0)
            controls.Controls.Add(keyStatus, 2, 0)
            Dim keyBytes As Byte() = Nothing
            Dim removeKey = False
            Dim keyRow = Row(panel, L10n.T("Chiave privata", "Private key"), controls, 48)
            Dim passRow = Row(panel, "Passphrase", pass, 48)
            panel.GetControlFromPosition(1, passRow).Height = 38
            Row(panel, "", replacePass)
            Dim probe = DialogButton(L10n.T("Rileva", "Detect"))
            probe.AutoSize = False
            probe.MinimumSize = Size.Empty
            probe.Dock = DockStyle.Fill
            probe.Margin = New Padding(8, 0, 0, 0)
            Dim pinRow As New TableLayoutPanel With {.ColumnCount = 2, .RowCount = 1, .Height = 38}
            pinRow.RowStyles.Add(New RowStyle(SizeType.Percent, 100))
            pinRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            pinRow.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 103))
            pin.AccessibleName = L10n.T("Impronta server", "Server fingerprint")
            Dim pinFrame As New DialogInputFrame(pin) With {.Dock = DockStyle.Fill}
            pinRow.Controls.Add(pinFrame, 0, 0)
            pinRow.Controls.Add(probe, 1, 0)
            Dim fingerprintRow = Row(panel, L10n.T("Impronta server", "Server fingerprint"), pinRow, 48)
            Dim fitKeyActions As Action = Sub()
                                              Dim buttons = {fileButton, forget, probe}
                                              Dim width = Math.Max(dialog.LogicalToDeviceUnits(96),
                                                  buttons.Max(Function(b) MeasureCaption(b, b.Text).Width + b.Padding.Horizontal + b.Margin.Horizontal + dialog.LogicalToDeviceUnits(10)))
                                              Dim boxHeight = Math.Max(dialog.LogicalToDeviceUnits(38), buttons.Max(Function(b) DashboardButtonHeight(b)))
                                              controls.ColumnStyles(0).Width = width
                                              controls.ColumnStyles(1).Width = width
                                              pinRow.ColumnStyles(1).Width = width
                                              controls.Height = boxHeight
                                              pinRow.Height = boxHeight
                                              panel.GetControlFromPosition(1, passRow).Height = boxHeight
                                              For Each i In {keyRow, passRow, fingerprintRow}
                                                  panel.RowStyles(i).Height = boxHeight + dialog.LogicalToDeviceUnits(10)
                                              Next
                                          End Sub
            AddHandler dialog.Shown, Sub() fitKeyActions()
            AddHandler dialog.FontChanged, Sub() fitKeyActions()
            AddHandler probe.Click,
                Async Sub()
                    probe.Enabled = False
                    Try
                        Dim found = Await ShutdownService.DetectFingerprintAsync(device)
                        If dialog.IsDisposed OrElse Not ValidateFingerprint(found) Then Return
                        If MessageBox.Show(dialog,
                                           $"SHA256:{found}" & Environment.NewLine & Environment.NewLine &
                                           L10n.T("Confronta l'impronta con la chiave pubblica del server da una console fidata. Corrisponde?", "Compare the fingerprint with the server’s public key from a trusted console. Does it match?"),
                                           L10n.T("Impronta SSH rilevata", "SSH fingerprint detected"), MessageBoxButtons.YesNo,
                                           MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) = DialogResult.Yes Then
                            pin.Text = "SHA256:" & found
                        End If
                    Catch
                        If Not dialog.IsDisposed Then MessageBox.Show(dialog, L10n.T("Impossibile rilevare l'impronta. Controlla host, porta e connessione.", "Could not detect the fingerprint. Check the host, port and connection."))
                    Finally
                        If Not dialog.IsDisposed Then probe.Enabled = True
                    End Try
                End Sub

            Dim fpHelp As New Label With {.Text = L10n.T("Usa l’impronta SHA256 verificata sull’host (non la chiave privata). La chiave privata e la passphrase vengono copiate e cifrate per il tuo utente Windows.", "Use the verified SHA256 fingerprint of the host, not the private key. The private key and passphrase are copied and encrypted for your Windows user."),
                                          .ForeColor = Muted, .Dock = DockStyle.Fill}
            Row(panel, "", fpHelp, 83)
            fpHelp.Dock = DockStyle.Fill
            fpHelp.Padding = New Padding(0, 12, 0, 0)
            AddHandler fileButton.Click, Sub()
                                             Using picker As New OpenFileDialog With {.Title = L10n.T("Importa chiave SSH privata", "Import SSH private key"),
                                                                                      .Filter = L10n.T("File chiave SSH|*.*", "SSH key file|*.*")}
                                                 If picker.ShowDialog(dialog) <> DialogResult.OK Then Return
                                                 Try
                                                     Dim length = New FileInfo(picker.FileName).Length
                                                     If length <= 0 OrElse length > 262144 Then Throw New InvalidDataException()
                                                     Dim raw = File.ReadAllBytes(picker.FileName)
                                                     If raw.Length > 262144 Then Throw New InvalidDataException()
                                                     If keyBytes IsNot Nothing Then CryptographicOperations.ZeroMemory(keyBytes)
                                                     keyBytes = raw
                                                     removeKey = False
                                                     keyStatus.Text = L10n.T("Da salvare", "Not saved yet")
                                                 Catch
                                                     MessageBox.Show(dialog, L10n.T("Il file non è leggibile o supera 256 KB.", "The file is unreadable or larger than 256 KB."))
                                                 End Try
                                             End Using
                                         End Sub
            AddHandler forget.Click, Sub()
                                         If keyBytes IsNot Nothing Then CryptographicOperations.ZeroMemory(keyBytes)
                                         keyBytes = Nothing
                                         removeKey = True
                                         keyStatus.Text = L10n.T("Da rimuovere", "Marked for removal")
                                     End Sub
            Dim result = device.Copy()
            Dim save = DialogButton(L10n.T("Salva", "Save"), True)
            Buttons(dialog, panel, save)
            AddHandler save.Click, Sub()
                                       Dim fingerprint = NormalizeFingerprint(pin.Text)
                                       If fingerprint <> "" AndAlso Not ValidateFingerprint(fingerprint) Then
                                           MessageBox.Show(dialog, L10n.T("Impronta SHA256 non valida.", "Invalid SHA256 fingerprint."))
                                           Return
                                       End If
                                       Dim existing As StoredSecrets = Nothing
                                       Try
                                           If removeKey Then
                                               result.CredentialBlob = Nothing
                                           ElseIf keyBytes IsNot Nothing OrElse replacePass.Checked OrElse pass.Text <> "" Then
                                               If device.CredentialBlob IsNot Nothing AndAlso keyBytes Is Nothing Then existing = SettingsStore.Unprotect(device)
                                               Dim bytes = If(keyBytes, existing?.PrivateKey)
                                               If bytes Is Nothing Then
                                                   MessageBox.Show(dialog, L10n.T("Importa prima una chiave privata.", "Import a private key first."))
                                                   Return
                                               End If
                                               Dim phrase = pass.Text
                                               Using stream As New MemoryStream(bytes, False),
                                                     parsed As PrivateKeyFile = If(phrase = "", New PrivateKeyFile(stream), New PrivateKeyFile(stream, phrase))
                                                   result.CredentialBlob = SettingsStore.Protect(device.Id, New StoredSecrets With {
                                                        .PrivateKey = bytes, .Passphrase = phrase
                                                   })
                                               End Using
                                           End If
                                           result.HostKeyFingerprint = fingerprint
                                           dialog.DialogResult = DialogResult.OK
                                       Catch
                                           MessageBox.Show(dialog, L10n.T("Chiave o passphrase non valida, oppure credenziali non decifrabili da questo utente. Nessuna modifica è stata salvata.", "Invalid key or passphrase, or these credentials cannot be decrypted by this user. No changes were saved."))
                                       Finally
                                           If existing?.PrivateKey IsNot Nothing Then CryptographicOperations.ZeroMemory(existing.PrivateKey)
                                           If existing IsNot Nothing Then existing.Passphrase = ""
                                       End Try
                                   End Sub
            Try
                ShowThemedDialog(dialog)
                If dialog.ShowDialog(Me) = DialogResult.OK Then StoreDevice(device, result)
            Finally
                pass.Clear()
                If keyBytes IsNot Nothing Then CryptographicOperations.ZeroMemory(keyBytes)
            End Try
        End Using
    End Sub

    Friend Shared Function ValidateFingerprint(fp As String) As Boolean
        If fp.Length <> 43 Then Return False
        Try
            Dim raw = Convert.FromBase64String(fp & "=")
            Return raw.Length = 32 AndAlso Convert.ToBase64String(raw).TrimEnd("="c) = fp
        Catch ex As FormatException
            Return False
        End Try
    End Function

    Private Async Sub StartShutdown(sender As Object, args As EventArgs)
        If _running IsNot Nothing OrElse _loadFailed Then Return
        Dim selected = _settings.Devices.Where(Function(d) _selection.Contains(d.Id)).ToList()
        If selected.Count = 0 Then Return
        Dim local = selected.Any(Function(d) IsLocal(d))
        Dim missing = selected.FirstOrDefault(Function(d) Not IsLocal(d) AndAlso
                                                   (Not SettingsStore.HasSshCredential(d) OrElse Not ValidateFingerprint(d.HostKeyFingerprint)))
        If missing IsNot Nothing Then
            AppendLog(L10n.T($"{missing.DisplayName}: completa accesso e impronta SSH prima di avviare. Nessun comando inviato.", $"{missing.DisplayName}: configure SSH sign-in and verify the fingerprint first. No command was sent."), LogLevel.Error)
            Return
        End If
        Dim remoteGroups = selected.Where(Function(d) Not IsLocal(d)).GroupBy(AddressOf ShutdownSequence.EffectiveGroup).
            OrderBy(Function(g) g.Key).ToArray()
        Dim stages = remoteGroups.Select(Function(g)
            Dim stage = If(g.Key = ShutdownSequence.AutomaticGatewayGroup, L10n.T("Router alla fine", "Router last"),
                           L10n.T($"Gruppo {g.Key}", $"Group {g.Key}"))
            Return stage & ": " & String.Join(", ", g.Select(Function(d) d.DisplayName))
        End Function).ToList()
        If local Then stages.Add(L10n.T("Ultimo: ", "Last: ") & selected.First(Function(d) IsLocal(d)).DisplayName)
        Dim prompt = L10n.T("Spegnere questi dispositivi?", "Shut down these devices?") & Environment.NewLine & Environment.NewLine &
            String.Join(Environment.NewLine, stages)
        If remoteGroups.Length > 0 AndAlso selected.Any(Function(d)
            Return d.ProfileId = DeviceCatalog.Opnsense AndAlso d.ShutdownGroup > 0 AndAlso
                selected.Any(Function(other) other.Id <> d.Id AndAlso Not IsLocal(other) AndAlso
                    ShutdownSequence.EffectiveGroup(other) >= ShutdownSequence.EffectiveGroup(d))
        End Function) Then
            prompt &= Environment.NewLine & Environment.NewLine &
                L10n.T("OPNsense è configurato insieme o prima di altri host. Se instrada la loro rete, potrebbe interrompere lo spegnimento.", "OPNsense is configured with or before other hosts. If it routes their traffic, it may interrupt shutdown.")
        End If
        If local Then prompt &= Environment.NewLine & Environment.NewLine &
            L10n.T("Salva il lavoro aperto sul PC. Il PC verrà spento solo dopo la riuscita di tutti i dispositivi remoti.", "Save your open work. This PC will shut down only after all selected remote devices succeed.")
        If MessageBox.Show(Me, prompt, L10n.T("Conferma spegnimento", "Confirm shutdown"), MessageBoxButtons.YesNo,
                           MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
        If selected.Any(Function(d) PresenceFor(d) <> DevicePresence.Online) Then
            SyncPresence()
            AppendLog(L10n.T("Un dispositivo non è più raggiungibile. Nessun comando inviato.", "A device is no longer reachable. No command was sent."), LogLevel.Warning)
            Return
        End If
        _running = New CancellationTokenSource()
        UpdateButtons()
        AppendLog(L10n.T("Sequenza avviata.", "Shutdown sequence started."), LogLevel.Information)
        Dim service As New ShutdownService(AddressOf AppendLog)
        Try
            Dim localAttempted = False
            Dim ok = Await ShutdownSequence.RunAsync(selected, AddressOf service.ShutdownRemoteAsync,
                                                     Function()
                                                         localAttempted = True
                                                         Return service.ShutdownLocalWindows()
                                                     End Function, _running.Token, AddressOf ShowShutdownProgress)
            If ok Then
                AppendLog(L10n.T("Sequenza completata.", "Shutdown sequence completed."), LogLevel.Success)
            Else
                AppendLog(If(local AndAlso Not localAttempted, L10n.T("Sequenza interrotta o non verificata: il PC resta acceso. I comandi già inviati non vengono ritirati.", "Sequence interrupted or unverified: this PC will stay on. Commands already sent cannot be withdrawn."),
                             L10n.T("Sequenza non completata. Controlla l’attività per i singoli dispositivi.", "Shutdown sequence incomplete. Check the activity for each device.")), LogLevel.Warning)
            End If
        Catch
            AppendLog(L10n.T("Sequenza interrotta da un errore imprevisto.", "An unexpected error interrupted the shutdown sequence."), LogLevel.Error)
        Finally
            For Each card In _cards.Controls.OfType(Of GlassCard)()
                card.SetWorking(False)
            Next
            _running.Dispose()
            _running = Nothing
            UpdateButtons()
        End Try
    End Sub

    Friend Sub ShowShutdownProgress(device As DeviceDefinition, active As Boolean)
        If IsDisposed Then Return
        If InvokeRequired Then
            BeginInvoke(New Action(Of DeviceDefinition, Boolean)(AddressOf ShowShutdownProgress), device, active)
            Return
        End If
        Dim card = _cards.Controls.OfType(Of GlassCard)().FirstOrDefault(
            Function(entry) TypeOf entry.Tag Is Guid AndAlso DirectCast(entry.Tag, Guid) = device.Id)
        card?.SetWorking(active)
        If active Then card?.Update()
    End Sub

    Private Sub AppendLog(message As String, level As LogLevel)
        If IsDisposed Then Return
        If InvokeRequired Then
            BeginInvoke(New Action(Of String, LogLevel)(AddressOf AppendLog), message, level)
            Return
        End If
        _log.SelectionStart = _log.TextLength
        _log.SelectionColor = If(_lightPalette, If(level = LogLevel.Error OrElse level = LogLevel.Warning, Color.Maroon, If(level = LogLevel.Success, Color.DarkGreen, Color.FromArgb(23, 48, 52))), If(level = LogLevel.Error OrElse level = LogLevel.Warning, Danger, If(level = LogLevel.Success, Accent, Ink)))
        _log.AppendText($"{DateTime.Now:HH:mm:ss}  {message}{Environment.NewLine}")
        _log.ScrollToCaret()
    End Sub
End Class
