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
    Private ReadOnly _cards As New FlowLayoutPanel()
    Private ReadOnly _log As New RichTextBox()
    Private ReadOnly _selection As New HashSet(Of Guid)()
    Private ReadOnly _add As Button
    Private ReadOnly _start As Button
    Private ReadOnly _cancel As Button
    Private ReadOnly _status As New Label()
    Private _running As CancellationTokenSource
    Private _loadFailed As Boolean

    Public Sub New(Optional store As SettingsStore = Nothing)
        _store = If(store, New SettingsStore())
        Dim warning = ""
        Try
            _settings = _store.Load()
        Catch
            _settings = New AppSettings()
            _loadFailed = True
            warning = "Impossibile leggere la configurazione. Il file originale non è stato modificato."
        End Try

        Text = "SmartShutdown"
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath)
        StartPosition = FormStartPosition.CenterScreen
        FormBorderStyle = FormBorderStyle.FixedSingle
        MaximizeBox = False
        SizeGripStyle = SizeGripStyle.Hide
        ClientSize = New Size(850, 615)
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
                                         .SizeMode = PictureBoxSizeMode.Zoom, .Image = BrandPanel.Mark}
        heroGrid.Controls.Add(logo, 0, 0)
        heroGrid.SetRowSpan(logo, 2)
        Dim title = Caption("SmartShutdown", 21, Ink)
        title.Name = "ProductTitle"
        title.TextAlign = ContentAlignment.BottomLeft
        title.AutoEllipsis = False
        title.BackColor = Color.Transparent
        heroGrid.Controls.Add(title, 1, 0)
        Dim subtitle = Caption("Spegni i tuoi dispositivi, in sicurezza.", 10, Color.FromArgb(179, 213, 204))
        subtitle.TextAlign = ContentAlignment.TopLeft
        subtitle.BackColor = Color.Transparent
        heroGrid.Controls.Add(subtitle, 1, 1)
        _add = MakeButton("+  Add", True)
        _add.Dock = DockStyle.Fill
        _add.Margin = New Padding(6, 18, 0, 18)
        heroGrid.Controls.Add(_add, 2, 0)
        heroGrid.SetRowSpan(_add, 2)
        AddHandler _add.Click, Sub() EditDevice(Nothing)
        hero.Controls.Add(heroGrid)
        layout.Controls.Add(hero, 0, 0)

        Dim targets = SectionPanel("DISPOSITIVI")
        targets.Margin = New Padding(0, 0, 0, 10)
        _cards.Dock = DockStyle.Fill
        _cards.AutoScroll = True
        _cards.WrapContents = True
        _cards.Padding = New Padding(2, 0, 0, 0)
        _cards.Margin = New Padding(0)
        _cards.BackColor = Surface
        targets.Controls.Add(_cards, 0, 1)
        layout.Controls.Add(targets, 0, 1)
        AddHandler _cards.Resize, Sub() ResizeCards()

        Dim activity = SectionPanel("ATTIVITÀ")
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

        Dim footer = New TableLayoutPanel With {.Dock = DockStyle.Fill, .ColumnCount = 4, .RowCount = 1, .Padding = New Padding(0, 8, 0, 0)}
        footer.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        footer.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 47))
        footer.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 100))
        footer.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 180))
        _status.Dock = DockStyle.Fill
        _status.TextAlign = ContentAlignment.MiddleLeft
        _status.ForeColor = Muted
        _status.Tag = Muted
        footer.Controls.Add(_status, 0, 0)
        _cancel = MakeButton("Annulla")
        _start = MakeButton("Avvia spegnimento", True)
        _cancel.Dock = DockStyle.Fill
        _start.Dock = DockStyle.Fill
        PlaceThemeButton(footer)
        footer.Controls.Add(_cancel, 2, 0)
        footer.Controls.Add(_start, 3, 0)
        AddHandler _start.Click, AddressOf StartShutdown
        AddHandler _cancel.Click, Sub()
                                      If _running IsNot Nothing Then _running.Cancel()
                                      _cancel.Enabled = False
                                  End Sub
        layout.Controls.Add(footer, 0, 3)
        AddHandler FormClosing, Sub(sender, args)
                                    If _running Is Nothing Then Return
                                    args.Cancel = True
                                    AppendLog("Annulla e attendi la fine del controllo prima di chiudere.", LogLevel.Warning)
                                End Sub
        DeviceReorder.BindList(_cards, AddressOf MoveDevice)
        RenderCards()
        BeginThemeTracking()
        If warning <> "" Then AppendLog(warning, LogLevel.Error)
        If warning = "" Then AppendLog("Pronto. Seleziona i dispositivi da spegnere.", LogLevel.Information)
    End Sub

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
            Dim empty = Caption("Nessun dispositivo. Usa Add per iniziare.", 12, Muted)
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
        UpdateButtons()
    End Sub

    Private Sub ResizeCards()
        Dim width = Math.Max(LogicalToDeviceUnits(260), _cards.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - _cards.Padding.Horizontal - LogicalToDeviceUnits(5))
        Dim cardWidth = If(width >= LogicalToDeviceUnits(680), width \ 2 - LogicalToDeviceUnits(7), width - LogicalToDeviceUnits(7))
        For Each card In _cards.Controls.OfType(Of Panel)()
            card.Width = cardWidth
        Next
    End Sub

    Private Function BuildCard(device As DeviceDefinition) As Control
        Dim card As New GlassCard With {
            .Height = LogicalToDeviceUnits(111), .Width = LogicalToDeviceUnits(370),
            .Margin = New Padding(0, 0, LogicalToDeviceUnits(9), LogicalToDeviceUnits(9)),
            .Padding = New Padding(LogicalToDeviceUnits(9), LogicalToDeviceUnits(7), LogicalToDeviceUnits(8), LogicalToDeviceUnits(5)),
            .AccessibleName = device.DisplayName, .ColumnCount = 3, .RowCount = 4
        }
        card.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(50)))
        card.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        card.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, LogicalToDeviceUnits(105)))
        card.RowStyles.Add(New RowStyle(SizeType.Percent, 29))
        card.RowStyles.Add(New RowStyle(SizeType.Percent, 22))
        card.RowStyles.Add(New RowStyle(SizeType.Percent, 21))
        card.RowStyles.Add(New RowStyle(SizeType.Percent, 28))
        Dim picture As New PictureBox With {.Dock = DockStyle.Fill, .Margin = New Padding(1, 3, 8, 1),
                                             .SizeMode = PictureBoxSizeMode.Zoom, .Image = IconImage(device)}
        card.Controls.Add(picture, 0, 0)
        card.SetRowSpan(picture, 3)

        Dim tip As New ToolTip()
        AddHandler card.Disposed, Sub() tip.Dispose()
        Dim label = Caption(device.DisplayName, 11.5F, Ink)
        label.Font = New Font("Segoe UI", 11.5F, FontStyle.Bold)
        label.BackColor = Color.Transparent
        tip.SetToolTip(label, device.DisplayName)
        card.Controls.Add(label, 1, 0)

        Dim profile = FindProfile(device.ProfileId)
        Dim endpoint = If(IsLocal(device), "Windows · PC locale", $"{profile.Label}  ·  {device.UserName}@{device.Host}:{device.Port}")
        Dim description = Caption(endpoint, 9.0F, Muted)
        description.BackColor = Color.Transparent
        card.Controls.Add(description, 1, 1)
        card.SetColumnSpan(description, 2)
        tip.SetToolTip(description, endpoint)

        Dim badgeText = If(IsLocal(device), "Si spegne per ultimo se i remoti riescono",
                          If(device.CredentialBlob Is Nothing, "Importa la chiave SSH",
                             If(device.HostKeyFingerprint = "", "Verifica l’impronta SSH", "SSH configurato")))
        Dim badge = Caption(badgeText, 8.5F, If(IsLocal(device) OrElse device.CredentialBlob IsNot Nothing, Accent, Muted))
        badge.BackColor = Color.Transparent
        card.Controls.Add(badge, 1, 2)
        card.SetColumnSpan(badge, 2)
        tip.SetToolTip(badge, badgeText)

        Dim pick As New CheckBox With {.Text = "Includi", .UseVisualStyleBackColor = False, .BackColor = Color.Transparent, .ForeColor = Ink, .AutoSize = True, .Margin = New Padding(4, 0, 0, 0),
                                       .Checked = _selection.Contains(device.Id), .AccessibleName = "Includi " & device.DisplayName}
        card.SetSelected(pick.Checked)
        AddHandler pick.CheckedChanged, Sub()
                                            card.SetSelected(pick.Checked)
                                            If pick.Checked Then
                                                _selection.Add(device.Id)
                                            Else
                                                _selection.Remove(device.Id)
                                            End If
                                            UpdateButtons()
                                        End Sub
        card.Controls.Add(pick, 0, 3)
        card.SetColumnSpan(pick, 2)
        card.Tag = device.Id
        Dim grip = MakeButton("☰")
        grip.Width = LogicalToDeviceUnits(30)
        grip.Margin = New Padding(0)
        grip.Anchor = AnchorStyles.Right Or AnchorStyles.Top Or AnchorStyles.Bottom
        grip.Cursor = Cursors.SizeAll
        grip.Name = "order_" & device.Id.ToString("N")
        grip.AccessibleName = "Riordina " & device.DisplayName
        tip.SetToolTip(grip, "Trascina per riordinare, oppure usa le frecce")
        AddHandler grip.PreviewKeyDown, Sub(sender, args)
                                            If {Keys.Up, Keys.Down, Keys.Left, Keys.Right}.Contains(args.KeyCode) Then args.IsInputKey = True
                                        End Sub
        card.Controls.Add(grip, 2, 3)

        Dim tools As New TableLayoutPanel With {.Dock = DockStyle.Fill, .BackColor = Color.Transparent, .Margin = New Padding(0), .ColumnCount = 3, .RowCount = 1}
        For i = 0 To 2
            tools.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100.0F / 3.0F))
        Next
        Dim remove = MakeButton("×")
        Dim edit = MakeButton("✎")
        Dim ssh = MakeButton("🔑")
        For Each entry In {remove, edit, ssh}
            entry.Dock = DockStyle.Fill
            entry.Margin = New Padding(2, 0, 0, 0)
        Next
        remove.AccessibleName = "Elimina " & device.DisplayName
        edit.AccessibleName = "Modifica " & device.DisplayName
        ssh.AccessibleName = "Chiave SSH di " & device.DisplayName
        tip.SetToolTip(remove, "Elimina")
        tip.SetToolTip(edit, "Modifica")
        tip.SetToolTip(ssh, "Chiave SSH e passphrase")
        AddHandler remove.Click, Sub() RemoveDevice(device)
        AddHandler edit.Click, Sub() EditDevice(device)
        AddHandler ssh.Click, Sub() EditSecrets(device)
        If Not IsLocal(device) Then tools.Controls.Add(ssh, 0, 0)
        tools.Controls.Add(edit, 1, 0)
        tools.Controls.Add(remove, 2, 0)
        card.Controls.Add(tools, 2, 0)
        card.ConnectHover()
        DeviceReorder.BindCard(card, grip, _cards, AddressOf MoveDevice)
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
            Dim letter = If(IsLocal(device), "W", If(device.ProfileId = DeviceCatalog.Debian, "D", "O"))
            g.DrawString(letter, font, inkBrush, New RectangleF(0, 0, 72, 72), format)
        End Using
        Return bmp
    End Function

    Private Sub UpdateButtons()
        _status.Text = If(_loadFailed, "Configurazione non leggibile", If(_running Is Nothing, $"{_selection.Count} selezionati", "Spegnimento in corso…"))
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
        Catch
            MessageBox.Show(Me, "Impossibile salvare la configurazione. Nessuna modifica applicata.", "SmartShutdown",
                            MessageBoxButtons.OK, MessageBoxIcon.Error)
        End Try
    End Sub

    Private Sub RemoveDevice(device As DeviceDefinition)
        If MessageBox.Show(Me, $"Rimuovere «{device.DisplayName}» e le credenziali salvate da SmartShutdown?",
                           "Rimuovi dispositivo", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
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
        Return New Form With {.Text = title, .ClientSize = New Size(525, height), .FormBorderStyle = FormBorderStyle.FixedDialog,
                              .MaximizeBox = False, .MinimizeBox = False, .ShowInTaskbar = False, .StartPosition = FormStartPosition.CenterParent,
                              .BackColor = Bg, .ForeColor = Ink, .Font = New Font("Segoe UI", 10), .AutoScaleMode = AutoScaleMode.Dpi}
    End Function

    Private Shared Function Fields(dialog As Form) As TableLayoutPanel
        Dim panel As New TableLayoutPanel With {.Dock = DockStyle.Fill, .Padding = New Padding(18), .ColumnCount = 2, .AutoScroll = True}
        panel.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 135))
        panel.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
        dialog.Controls.Add(panel)
        Return panel
    End Function

    Private Shared Function Row(panel As TableLayoutPanel, label As String, field As Control, Optional height As Integer = 41) As Integer
        Dim index = panel.RowCount
        panel.RowCount += 1
        panel.RowStyles.Add(New RowStyle(SizeType.Absolute, height))
        panel.Controls.Add(Caption(label, 9.5F, Muted), 0, index)
        field.Anchor = AnchorStyles.Left Or AnchorStyles.Right
        panel.Controls.Add(field, 1, index)
        Return index
    End Function

    Private Shared Function Input(value As String, limit As Integer) As TextBox
        Return New TextBox With {.Text = value, .MaxLength = limit, .BackColor = Surface, .ForeColor = Ink, .BorderStyle = BorderStyle.FixedSingle}
    End Function

    Private Shared Sub Buttons(dialog As Form, fieldsPanel As TableLayoutPanel, save As Button)
        Dim cancel = MakeButton("Annulla")
        cancel.DialogResult = DialogResult.Cancel
        Dim actions As New FlowLayoutPanel With {.FlowDirection = FlowDirection.RightToLeft, .WrapContents = False, .Height = 43}
        actions.Controls.Add(save)
        actions.Controls.Add(cancel)
        Row(fieldsPanel, "", actions, 50)
        dialog.AcceptButton = save
        dialog.CancelButton = cancel
    End Sub

    Private Sub EditDevice(original As DeviceDefinition)
        Dim draft = If(original Is Nothing, New DeviceDefinition With {.ProfileId = DeviceCatalog.Debian, .UserName = "root"}, original.Copy())
        Using dialog = NewDialog(If(original Is Nothing, "Aggiungi dispositivo", "Modifica dispositivo"))
            Dim panel = Fields(dialog)
            Dim kind As New ComboBox With {.DropDownStyle = ComboBoxStyle.DropDownList, .BackColor = Surface, .ForeColor = Ink}
            For Each profile In Profiles
                If profile.Id <> DeviceCatalog.Windows OrElse IsLocal(draft) OrElse Not _settings.Devices.Any(Function(d) IsLocal(d)) Then
                    kind.Items.Add(profile)
                End If
            Next
            kind.SelectedItem = FindProfile(draft.ProfileId)
            If kind.SelectedIndex < 0 Then kind.SelectedIndex = 0
            Dim name = Input(draft.DisplayName, 64)
            Dim address = Input(draft.Host, 253)
            Dim port As New NumericUpDown With {.Minimum = 1, .Maximum = 65535, .Value = Math.Clamp(draft.Port, 1, 65535),
                                               .BackColor = Surface, .ForeColor = Ink}
            Dim user = Input(draft.UserName, 64)
            Dim iconButton = MakeButton(If(draft.IconPng Is Nothing, "Scegli icona…", "Cambia icona…"))
            Dim clearIcon = MakeButton("Predefinita")
            Dim icons As New FlowLayoutPanel With {.Height = 40, .WrapContents = False}
            icons.Controls.Add(iconButton)
            icons.Controls.Add(clearIcon)
            Row(panel, "Tipo", kind)
            Row(panel, "Nome", name)
            Dim addressRow = Row(panel, "Host / IP", address)
            Dim portRow = Row(panel, "Porta SSH", port)
            Dim userRow = Row(panel, "Utente SSH", user)
            Row(panel, "Icona", icons, 45)
            Dim updateMode As Action = Sub()
                                           Dim local = DirectCast(kind.SelectedItem, DeviceProfile).Id = DeviceCatalog.Windows
                                           panel.SuspendLayout()
                                           For Each fieldRow In {addressRow, portRow, userRow}
                                               panel.RowStyles(fieldRow).Height = If(local, 0, dialog.LogicalToDeviceUnits(41))
                                               panel.GetControlFromPosition(0, fieldRow).Visible = Not local
                                               panel.GetControlFromPosition(1, fieldRow).Visible = Not local
                                           Next
                                           Dim size = dialog.ClientSize
                                           size.Height = dialog.LogicalToDeviceUnits(If(local, 237, 360))
                                           dialog.ClientSize = size
                                           panel.ResumeLayout(True)
                                       End Sub
            AddHandler kind.SelectedIndexChanged, Sub() updateMode()
            updateMode()
            AddHandler clearIcon.Click, Sub()
                                            draft.IconPng = Nothing
                                            iconButton.Text = "Scegli icona…"
                                        End Sub
            AddHandler iconButton.Click, Sub()
                                             Using picker As New OpenFileDialog With {.Filter = "Icone e immagini|*.ico;*.png;*.jpg;*.jpeg;*.bmp"}
                                                 If picker.ShowDialog(dialog) <> DialogResult.OK Then Return
                                                 Try
                                                     draft.IconPng = ImportIcon(picker.FileName)
                                                     iconButton.Text = "Icona scelta"
                                                 Catch
                                                     MessageBox.Show(dialog, "Immagine non valida o troppo grande (massimo 2 MB).")
                                                 End Try
                                             End Using
                                         End Sub
            Dim save = MakeButton("Salva", True)
            Buttons(dialog, panel, save)
            AddHandler save.Click, Sub()
                                       draft.ProfileId = DirectCast(kind.SelectedItem, DeviceProfile).Id
                                       draft.DisplayName = name.Text.Trim()
                                       draft.Host = If(IsLocal(draft), "", address.Text.Trim())
                                       draft.Port = Decimal.ToInt32(port.Value)
                                       draft.UserName = If(IsLocal(draft), "", user.Text.Trim())
                                       If draft.DisplayName = "" OrElse (Not IsLocal(draft) AndAlso
                                           (Uri.CheckHostName(draft.Host) = UriHostNameType.Unknown OrElse draft.UserName = "" OrElse draft.UserName.Any(AddressOf Char.IsWhiteSpace))) Then
                                           MessageBox.Show(dialog, "Inserisci nome, indirizzo valido e utente SSH.")
                                           Return
                                       End If
                                       If Not IsLocal(draft) AndAlso _settings.Devices.Any(
                                           Function(d) d.Id <> draft.Id AndAlso Not IsLocal(d) AndAlso d.Port = draft.Port AndAlso
                                           String.Equals(d.Host, draft.Host, StringComparison.OrdinalIgnoreCase)) Then
                                           MessageBox.Show(dialog, "Esiste già un dispositivo con questo indirizzo e porta.")
                                           Return
                                       End If
                                       If IsLocal(draft) Then
                                           draft.CredentialBlob = Nothing
                                           draft.HostKeyFingerprint = ""
                                       ElseIf original IsNot Nothing AndAlso
                                           (Not String.Equals(original.Host, draft.Host, StringComparison.OrdinalIgnoreCase) OrElse original.Port <> draft.Port) Then
                                           draft.HostKeyFingerprint = ""
                                       End If
                                       dialog.DialogResult = DialogResult.OK
                                   End Sub
            ShowThemedDialog(dialog)
            If dialog.ShowDialog(Me) = DialogResult.OK Then StoreDevice(original, draft)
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
            Dim replacePass As New CheckBox With {.Text = "Sostituisci passphrase (vuota = rimuovi)", .AutoSize = True, .ForeColor = Ink}
            Dim fileButton = MakeButton("Importa…")
            Dim forget = MakeButton("Rimuovi")
            Dim keyStatus = Caption(If(device.CredentialBlob Is Nothing, "Nessuna chiave", "Chiave salvata"), 9, Muted)
            keyStatus.Width = 108
            keyStatus.Dock = DockStyle.None
            keyStatus.Height = 34
            Dim controls As New FlowLayoutPanel With {.WrapContents = False, .Height = 41}
            controls.Controls.Add(fileButton)
            controls.Controls.Add(forget)
            controls.Controls.Add(keyStatus)
            Dim keyBytes As Byte() = Nothing
            Dim removeKey = False
            Row(panel, "Chiave privata", controls)
            Row(panel, "Passphrase", pass)
            Row(panel, "", replacePass)
            Dim probe = MakeButton("Rileva")
            probe.Width = 86
            Dim pinRow As New TableLayoutPanel With {.ColumnCount = 2, .RowCount = 1, .Height = 38}
            pinRow.ColumnStyles.Add(New ColumnStyle(SizeType.Percent, 100))
            pinRow.ColumnStyles.Add(New ColumnStyle(SizeType.Absolute, 90))
            pin.Anchor = AnchorStyles.Left Or AnchorStyles.Right
            pinRow.Controls.Add(pin, 0, 0)
            pinRow.Controls.Add(probe, 1, 0)
            Row(panel, "Impronta server", pinRow)
            AddHandler probe.Click,
                Async Sub()
                    probe.Enabled = False
                    Try
                        Dim found = Await ShutdownService.DetectFingerprintAsync(device)
                        If dialog.IsDisposed OrElse Not ValidateFingerprint(found) Then Return
                        If MessageBox.Show(dialog,
                                           $"SHA256:{found}" & Environment.NewLine & Environment.NewLine &
                                           "Confronta l'impronta con la chiave pubblica del server da una console fidata. Corrisponde?",
                                           "Impronta SSH rilevata", MessageBoxButtons.YesNo,
                                           MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) = DialogResult.Yes Then
                            pin.Text = "SHA256:" & found
                        End If
                    Catch
                        If Not dialog.IsDisposed Then MessageBox.Show(dialog, "Impossibile rilevare l'impronta. Controlla host, porta e connessione.")
                    Finally
                        If Not dialog.IsDisposed Then probe.Enabled = True
                    End Try
                End Sub

            Dim fpHelp As New Label With {.Text = "Usa l’impronta SHA256 verificata sull’host (non la chiave privata). La chiave privata e la passphrase vengono copiate e cifrate per il tuo utente Windows.",
                                          .ForeColor = Muted, .Dock = DockStyle.Fill}
            Row(panel, "", fpHelp, 83)
            AddHandler fileButton.Click, Sub()
                                             Using picker As New OpenFileDialog With {.Title = "Importa chiave SSH privata",
                                                                                      .Filter = "File chiave SSH|*.*"}
                                                 If picker.ShowDialog(dialog) <> DialogResult.OK Then Return
                                                 Try
                                                     Dim length = New FileInfo(picker.FileName).Length
                                                     If length <= 0 OrElse length > 262144 Then Throw New InvalidDataException()
                                                     Dim raw = File.ReadAllBytes(picker.FileName)
                                                     If raw.Length > 262144 Then Throw New InvalidDataException()
                                                     If keyBytes IsNot Nothing Then CryptographicOperations.ZeroMemory(keyBytes)
                                                     keyBytes = raw
                                                     removeKey = False
                                                     keyStatus.Text = "Da salvare"
                                                 Catch
                                                     MessageBox.Show(dialog, "Il file non è leggibile o supera 256 KB.")
                                                 End Try
                                             End Using
                                         End Sub
            AddHandler forget.Click, Sub()
                                         If keyBytes IsNot Nothing Then CryptographicOperations.ZeroMemory(keyBytes)
                                         keyBytes = Nothing
                                         removeKey = True
                                         keyStatus.Text = "Da rimuovere"
                                     End Sub
            Dim result = device.Copy()
            Dim save = MakeButton("Salva", True)
            Buttons(dialog, panel, save)
            AddHandler save.Click, Sub()
                                       Dim fingerprint = NormalizeFingerprint(pin.Text)
                                       If fingerprint <> "" AndAlso Not ValidateFingerprint(fingerprint) Then
                                           MessageBox.Show(dialog, "Impronta SHA256 non valida.")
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
                                                   MessageBox.Show(dialog, "Importa prima una chiave privata.")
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
                                           MessageBox.Show(dialog, "Chiave o passphrase non valida, oppure credenziali non decifrabili da questo utente. Nessuna modifica è stata salvata.")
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
                                                   (d.CredentialBlob Is Nothing OrElse Not ValidateFingerprint(d.HostKeyFingerprint)))
        If missing IsNot Nothing Then
            AppendLog($"{missing.DisplayName}: completa chiave e impronta SSH prima di avviare. Nessun comando inviato.", LogLevel.Error)
            Return
        End If
        Dim prompt = "Spegnere questi dispositivi?" & Environment.NewLine & Environment.NewLine &
            String.Join(Environment.NewLine, selected.Select(Function(d) "• " & d.DisplayName))
        If local Then prompt &= Environment.NewLine & Environment.NewLine &
            "Salva il lavoro aperto sul PC. Il PC verrà spento solo dopo la riuscita di tutti i dispositivi remoti."
        If MessageBox.Show(Me, prompt, "Conferma spegnimento", MessageBoxButtons.YesNo,
                           MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) <> DialogResult.Yes Then Return
        _running = New CancellationTokenSource()
        UpdateButtons()
        AppendLog("Sequenza avviata.", LogLevel.Information)
        Dim service As New ShutdownService(AddressOf AppendLog)
        Try
            Dim localAttempted = False
            Dim ok = Await ShutdownSequence.RunAsync(selected, AddressOf service.ShutdownRemoteAsync,
                                                     Function()
                                                         localAttempted = True
                                                         Return service.ShutdownLocalWindows()
                                                     End Function, _running.Token)
            If ok Then
                AppendLog("Sequenza completata.", LogLevel.Success)
            Else
                AppendLog(If(local AndAlso Not localAttempted, "Sequenza interrotta o non verificata: il PC resta acceso. I comandi già inviati non vengono ritirati.",
                             "Sequenza non completata. Controlla l’attività per i singoli dispositivi."), LogLevel.Warning)
            End If
        Catch
            AppendLog("Sequenza interrotta da un errore imprevisto.", LogLevel.Error)
        Finally
            _running.Dispose()
            _running = Nothing
            UpdateButtons()
        End Try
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
