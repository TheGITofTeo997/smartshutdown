Imports System.Drawing
Imports System.Windows.Forms
Imports Microsoft.Win32

Friend Module AppTheme
    Friend Function Normalize(value As String) As String
        Select Case value
            Case "light", "dark" : Return value
            Case Else : Return "system"
        End Select
    End Function

    Friend Function IsLight(mode As String) As Boolean
        If Normalize(mode) = "light" Then Return True
        If Normalize(mode) = "dark" Then Return False
        Try
            Dim value = Registry.GetValue("HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                                          "AppsUseLightTheme", 1)
            Return Convert.ToInt32(value) <> 0
        Catch
            Return SystemColors.Window.GetBrightness() > 0.5F
        End Try
    End Function
End Module

Partial Friend NotInheritable Class SSMainForm
    Private ReadOnly _themeButton As New ThemeIconButton()
    Private _lightPalette As Boolean
    Private _liveTheme As Boolean
    Private _themeMenu As ContextMenuStrip

    Private Sub PlaceThemeButton(footer As TableLayoutPanel)
        _themeButton.Dock = DockStyle.Fill
        _themeButton.Margin = New Padding(3)
        _themeButton.FlatStyle = FlatStyle.Flat
        _themeButton.FlatAppearance.BorderSize = 1
        _themeButton.Cursor = Cursors.Hand
        _themeButton.UseVisualStyleBackColor = False
        _themeButton.Name = "ThemeButton"
        footer.Controls.Add(_themeButton, 1, 0)
        Dim tip As New ToolTip()
        tip.SetToolTip(_themeButton, L10n.T("Tema: chiaro, scuro o sistema", "Theme: light, dark or system"))
        AddHandler _themeButton.Disposed, Sub() tip.Dispose()
        AddHandler _themeButton.Click, Sub() ShowThemes()
    End Sub

    Private Sub ShowThemes()
        _themeMenu?.Dispose()
        _themeMenu = New ContextMenuStrip With {.ShowCheckMargin = True, .ShowImageMargin = False}
        For Each optionPair In {("system", L10n.T("Segui il sistema", "Follow Windows")), ("light", L10n.T("Chiaro", "Light")), ("dark", L10n.T("Scuro", "Dark"))}
            Dim mode = optionPair.Item1
            Dim item As New ToolStripMenuItem(optionPair.Item2) With {.Checked = mode = AppTheme.Normalize(_settings.ThemeMode)}
            AddHandler item.Click, Sub() SaveThemeMode(mode)
            _themeMenu.Items.Add(item)
        Next
        _themeMenu.Show(_themeButton, New Point(0, 0), ToolStripDropDownDirection.AboveRight)
    End Sub

    Friend Sub SaveThemeMode(mode As String)
        mode = AppTheme.Normalize(mode)
        If Not _loadFailed Then
            Try
                _store.Save(New AppSettings With {.Devices = _settings.Devices, .ThemeMode = mode})
            Catch
                MessageBox.Show(Me, L10n.T("Impossibile salvare la preferenza del tema.", "Could not save your theme preference."), "SmartShutdown",
                                MessageBoxButtons.OK, MessageBoxIcon.Error)
                Return
            End Try
        End If
        _settings.ThemeMode = mode
        RefreshTheme(True)
    End Sub

    Private Sub BeginThemeTracking()
        Try
            AddHandler SystemEvents.UserPreferenceChanged, AddressOf PreferenceChanged
            _liveTheme = True
        Catch ex As InvalidOperationException
            ' Activation still refreshes Windows preferences when notifications are unavailable.
        End Try
        AddHandler Activated, Sub() RefreshTheme(False)
        AddHandler Disposed, Sub()
                                 If _liveTheme Then RemoveHandler SystemEvents.UserPreferenceChanged, AddressOf PreferenceChanged
                                 _themeMenu?.Dispose()
                             End Sub
        RefreshTheme(True)
    End Sub

    Private Sub PreferenceChanged(sender As Object, args As UserPreferenceChangedEventArgs)
        If Not IsHandleCreated OrElse IsDisposed Then Return
        Try
            BeginInvoke(New Action(Sub() RefreshTheme(False)))
        Catch ex As InvalidOperationException
        End Try
    End Sub

    Private Sub RefreshTheme(force As Boolean)
        If IsDisposed Then Return
        Dim light = AppTheme.IsLight(_settings.ThemeMode)
        If Not force AndAlso light = _lightPalette Then Return
        _lightPalette = light
        _themeButton.Tag = False
        _themeButton.SetMode(AppTheme.Normalize(_settings.ThemeMode))
        StyleTree(Me)
        If _log IsNot Nothing AndAlso _log.TextLength > 0 Then
            _log.SelectAll()
            _log.SelectionColor = If(light, Color.FromArgb(22, 42, 48), Ink)
            _log.SelectionStart = _log.TextLength
            _log.SelectionLength = 0
        End If
    End Sub

    Private Sub StyleTree(control As Control)
        Dim light = _lightPalette
        Dim textColor = If(light, Color.FromArgb(23, 48, 52), Ink)
        Dim mutedColor = If(light, Color.FromArgb(55, 80, 83), Muted)
        Dim surfaceColor = If(light, Color.FromArgb(250, 253, 252), Surface)
        If TypeOf control Is BrandPanel Then
            DirectCast(control, BrandPanel).SetLight(light)
        ElseIf TypeOf control Is GlassCard Then
            DirectCast(control, GlassCard).SetLight(light)
        ElseIf TypeOf control Is Form Then
            control.BackColor = If(light, Color.FromArgb(232, 241, 238), Bg)
            control.ForeColor = textColor
        ElseIf TypeOf control Is RichTextBox Then
            control.BackColor = If(light, Color.FromArgb(240, 247, 245), Color.FromArgb(12, 20, 27))
            control.ForeColor = textColor
        ElseIf control.Name = "SurfacePanel" OrElse Object.ReferenceEquals(control, _cards) Then
            control.BackColor = surfaceColor
            control.ForeColor = textColor
        ElseIf TypeOf control Is TextBox OrElse TypeOf control Is ComboBox OrElse TypeOf control Is NumericUpDown Then
            control.BackColor = surfaceColor
            control.ForeColor = textColor
        ElseIf TypeOf control Is Button Then
            Dim button = DirectCast(control, Button)
            Dim primary = TypeOf button.Tag Is Boolean AndAlso CBool(button.Tag)
            button.BackColor = If(primary, If(light, Color.FromArgb(0, 109, 88), Accent),
                                  If(light, Color.FromArgb(225, 238, 233), Color.FromArgb(39, 55, 70)))
            button.ForeColor = If(primary, If(light, Color.White, Bg), textColor)
            button.FlatAppearance.BorderColor = If(light, Color.FromArgb(158, 190, 181), Color.FromArgb(72, 101, 112))
            button.FlatAppearance.MouseOverBackColor = If(primary, If(light, Color.FromArgb(0, 89, 72), Color.FromArgb(140, 242, 211)),
                                                          If(light, Color.FromArgb(206, 232, 224), Color.FromArgb(53, 78, 91)))
            button.FlatAppearance.MouseDownBackColor = If(primary, If(light, Color.FromArgb(0, 76, 62), Color.FromArgb(78, 192, 166)),
                                                          If(light, Color.FromArgb(183, 219, 207), Color.FromArgb(28, 50, 62)))
        ElseIf TypeOf control Is Label Then
            Dim authored = If(TypeOf control.Tag Is Color, DirectCast(control.Tag, Color), Muted)
            control.ForeColor = If(Not light, authored,
                If(authored = Ink, textColor, If(authored = Accent, Color.FromArgb(0, 103, 84), mutedColor)))
        ElseIf TypeOf control Is CheckBox Then
            control.ForeColor = textColor
        End If
        For Each child As Control In control.Controls
            StyleTree(child)
        Next
        control.Invalidate()
    End Sub

    Private Sub ShowThemedDialog(dialog As Form)
        StyleTree(dialog)
    End Sub
End Class

Friend NotInheritable Class ThemeIconButton
    Inherits Button

    Private _mode As String = "system"

    Friend Sub SetMode(mode As String)
        _mode = mode
        AccessibleName = L10n.T("Tema: ", "Theme: ") & If(mode = "light", L10n.T("chiaro", "light"), If(mode = "dark", L10n.T("scuro", "dark"), L10n.T("sistema", "system")))
        Invalidate()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Dim g = e.Graphics
        g.SmoothingMode = Drawing2D.SmoothingMode.AntiAlias
        Dim d = LogicalToDeviceUnits(18)
        Dim x = (Width - d) \ 2
        Dim y = (Height - d) \ 2
        Using pen As New Pen(ForeColor, Math.Max(1, LogicalToDeviceUnits(1)))
            If _mode = "light" Then
                g.DrawEllipse(pen, x + d * 0.27F, y + d * 0.27F, d * 0.46F, d * 0.46F)
                For i = 0 To 7
                    Dim angle = i * Math.PI / 4
                    Dim dx = CSng(Math.Cos(angle))
                    Dim dy = CSng(Math.Sin(angle))
                    g.DrawLine(pen, x + d * (0.5F + dx * 0.35F), y + d * (0.5F + dy * 0.35F),
                               x + d * (0.5F + dx * 0.49F), y + d * (0.5F + dy * 0.49F))
                Next
            ElseIf _mode = "dark" Then
                Using crescent As New Drawing2D.GraphicsPath()
                    crescent.AddBezier(x + d * 0.7F, y + d * 0.09F, x + d * 0.11F, y - d * 0.06F,
                                      x - d * 0.08F, y + d * 0.63F, x + d * 0.37F, y + d * 0.86F)
                    crescent.AddBezier(x + d * 0.37F, y + d * 0.86F, x + d * 0.63F, y + d,
                                      x + d * 0.91F, y + d * 0.77F, x + d * 0.96F, y + d * 0.55F)
                    crescent.AddBezier(x + d * 0.96F, y + d * 0.55F, x + d * 0.49F, y + d * 0.75F,
                                      x + d * 0.28F, y + d * 0.35F, x + d * 0.7F, y + d * 0.09F)
                    crescent.CloseFigure()
                    g.DrawPath(pen, crescent)
                End Using
            Else
                g.DrawRectangle(pen, x + d * 0.08F, y + d * 0.11F, d * 0.84F, d * 0.62F)
                g.DrawLine(pen, x + d * 0.5F, y + d * 0.73F, x + d * 0.5F, y + d * 0.91F)
                g.DrawLine(pen, x + d * 0.3F, y + d * 0.91F, x + d * 0.7F, y + d * 0.91F)
            End If
        End Using
    End Sub
End Class
