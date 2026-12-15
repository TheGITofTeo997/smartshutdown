Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>Device-card finish. Paint-only: it does not change hit targets or device state.</summary>
Friend NotInheritable Class GlassCard
    Inherits TableLayoutPanel

    Private _spotlight As Point?
    Private _selectionActive As Boolean
    Private _working As Boolean
    Private _deviceIcon As Image
    Private _deviceName As String = ""
    Private _endpoint As String = ""
    Private _badge As String = ""
    Private _ready As Boolean
    Private ReadOnly _titleFont As New Font("Segoe UI", 11.5F, FontStyle.Bold)
    Private ReadOnly _metaFont As New Font("Segoe UI", 9.0F)
    Private ReadOnly _badgeFont As New Font("Segoe UI", 8.5F)

    Friend Sub SetContent(icon As Image, name As String, endpoint As String, badge As String, ready As Boolean)
        _deviceIcon?.Dispose()
        _deviceIcon = icon
        _deviceName = name
        _endpoint = endpoint
        _badge = badge
        _ready = ready
        UpdateAccessibleStatus()
        Invalidate()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        PaintGrip(e.Graphics)
        Dim cols = GetColumnWidths()
        Dim rows = GetRowHeights()
        If rows.Length < 3 OrElse cols.Length < 3 Then Return
        Dim x = Padding.Left + cols(0)
        Dim y = Padding.Top
        Dim textWidth = ClientSize.Width - Padding.Right - x
        If _deviceIcon IsNot Nothing Then
            Dim box = Math.Min(cols(0) - LogicalToDeviceUnits(9), rows(0) + rows(1) + rows(2))
            If box > 0 Then
                Dim iconScale = box / Math.Max(_deviceIcon.Width, _deviceIcon.Height)
                Dim iw = Math.Max(1, CInt(_deviceIcon.Width * iconScale))
                Dim ih = Math.Max(1, CInt(_deviceIcon.Height * iconScale))
                Dim left = Padding.Left + (box - iw) \ 2
                Dim top = y + (rows(0) + rows(1) + rows(2) - ih) \ 2
                Dim oldInterpolation = e.Graphics.InterpolationMode
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic
                Dim iconBounds As New Rectangle(left, top, iw, ih)
                If _working Then
                    Using faded As New Imaging.ImageAttributes()
                        faded.SetColorMatrix(New Imaging.ColorMatrix(New Single()() {
                            New Single() {0.30F, 0.30F, 0.30F, 0, 0},
                            New Single() {0.59F, 0.59F, 0.59F, 0, 0},
                            New Single() {0.11F, 0.11F, 0.11F, 0, 0},
                            New Single() {0, 0, 0, 0.66F, 0},
                            New Single() {0, 0, 0, 0, 1}}))
                        e.Graphics.DrawImage(_deviceIcon, iconBounds, 0, 0, _deviceIcon.Width, _deviceIcon.Height, GraphicsUnit.Pixel, faded)
                    End Using
                Else
                    e.Graphics.DrawImage(_deviceIcon, iconBounds)
                End If
                e.Graphics.InterpolationMode = oldInterpolation
            End If
        End If
        Dim offline = _working OrElse _presence = DevicePresence.Offline
        Dim ink = If(offline, If(_light, Color.FromArgb(75, 85, 88), Color.FromArgb(169, 180, 185)), If(_light, Color.FromArgb(23, 48, 52), Color.FromArgb(235, 243, 249)))
        Dim muted = If(_light, Color.FromArgb(55, 80, 83), Color.FromArgb(157, 176, 191))
        Dim accent = If(offline, muted, If(_light, Color.FromArgb(0, 103, 84), Color.FromArgb(106, 230, 190)))
        If SystemInformation.HighContrast Then
            ink = SystemColors.ControlLightLight
            muted = ink
            accent = ink
        End If
        Const flags As TextFormatFlags = TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine Or
            TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix Or TextFormatFlags.PreserveGraphicsClipping
        PaintPresence(e.Graphics)
        Dim space = LogicalToDeviceUnits(16)
        TextRenderer.DrawText(e.Graphics, _deviceName, _titleFont, New Rectangle(x + space, y, Math.Max(0, cols(1) - space), rows(0)), ink, flags)
        y += rows(0)
        TextRenderer.DrawText(e.Graphics, _endpoint, _metaFont, New Rectangle(x, y, textWidth, rows(1)), muted, flags)
        y += rows(1)
        TextRenderer.DrawText(e.Graphics, If(_working, L10n.T("Spegnimento in corso", "Shutting down"), _badge), _badgeFont, New Rectangle(x, y, textWidth, rows(2)), If(_ready AndAlso Not _working, accent, muted), flags)
        TextRenderer.DrawText(e.Graphics, IncludeCaption, _metaFont, IncludeTextBounds(), If(_presence = DevicePresence.Online, ink, muted), flags)
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then
            _deviceIcon?.Dispose()
            _titleFont.Dispose()
            _metaFont.Dispose()
            _badgeFont.Dispose()
        End If
        MyBase.Dispose(disposing)
    End Sub


    Private _light As Boolean
    Private _presence As DevicePresence = DevicePresence.Unknown
    Private _presencePulse As Single
    Private _include As CheckBox
    Private _includePressed As Boolean

    Friend ReadOnly Property IncludeCaption As String
        Get
            Return If(_presence = DevicePresence.Offline, L10n.T("Non raggiungibile", "Unreachable"),
                      If(_presence = DevicePresence.Unknown, L10n.T("In verifica…", "Checking…"), L10n.T("Includi", "Include")))
        End Get
    End Property

    Friend Sub BindInclude(check As CheckBox)
        _include = check
    End Sub

    Private Function IncludeTextBounds() As Rectangle
        If _include Is Nothing Then Return Rectangle.Empty
        Dim rows = GetRowHeights()
        If rows.Length < 4 Then Return Rectangle.Empty
        Return New Rectangle(_include.Right + LogicalToDeviceUnits(6), Padding.Top + rows(0) + rows(1) + rows(2),
                             LogicalToDeviceUnits(143), rows(3))
    End Function

    Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
        MyBase.OnMouseDown(e)
        _includePressed = e.Button = MouseButtons.Left AndAlso _include IsNot Nothing AndAlso
                          _include.Enabled AndAlso IncludeTextBounds().Contains(e.Location)
    End Sub

    Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
        Dim activate = _includePressed AndAlso e.Button = MouseButtons.Left AndAlso _include IsNot Nothing AndAlso
                       _include.Enabled AndAlso IncludeTextBounds().Contains(e.Location)
        _includePressed = False
        MyBase.OnMouseUp(e)
        If activate Then
            _include.Focus()
            _include.Checked = Not _include.Checked
        End If
    End Sub



    Friend ReadOnly Property GripBounds As Rectangle
        Get
            Dim rows = GetRowHeights()
            If rows.Length < 4 Then Return Rectangle.Empty
            Dim width = LogicalToDeviceUnits(30)
            Return New Rectangle(ClientSize.Width - Padding.Right - width, Padding.Top + rows(0) + rows(1) + rows(2), width, rows(3))
        End Get
    End Property

    Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
        Select Case keyData And Keys.KeyCode
            Case Keys.Left, Keys.Right, Keys.Up, Keys.Down, Keys.Escape
                Return True
        End Select
        Return MyBase.IsInputKey(keyData)
    End Function

    Protected Overrides Sub OnGotFocus(e As EventArgs)
        MyBase.OnGotFocus(e)
        Invalidate(GripBounds)
    End Sub

    Protected Overrides Sub OnLostFocus(e As EventArgs)
        MyBase.OnLostFocus(e)
        Invalidate(GripBounds)
    End Sub

    Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
        Cursor = If(Capture OrElse GripBounds.Contains(e.Location), Cursors.SizeAll, Cursors.Default)
        MyBase.OnMouseMove(e)
    End Sub

    Protected Overrides Sub OnMouseLeave(e As EventArgs)
        If Not Capture Then Cursor = Cursors.Default
        MyBase.OnMouseLeave(e)
    End Sub

    Private Sub PaintGrip(g As Graphics)
        Dim area = GripBounds
        If area.IsEmpty Then Return
        Dim state = g.Save()
        Try
            Dim x = area.Left + area.Width \ 2
            Dim y = area.Top + area.Height \ 2
            g.SmoothingMode = SmoothingMode.AntiAlias
            Dim tint = If(SystemInformation.HighContrast, SystemColors.ControlLightLight, If(_light, Color.FromArgb(55, 80, 83), Color.FromArgb(157, 176, 191)))
            Using p As New Pen(tint, Math.Max(1.35F, CSng(LogicalToDeviceUnits(1)))) With {.StartCap = LineCap.Round, .EndCap = LineCap.Round}
                For i = -1 To 1
                    Dim dy = LogicalToDeviceUnits(4) * i
                    g.DrawLine(p, x - LogicalToDeviceUnits(5), y + dy, x + LogicalToDeviceUnits(5), y + dy)
                Next
            End Using
            If Focused AndAlso ShowFocusCues Then ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(area, -2, -2))
        Finally
            g.Restore(state)
        End Try
    End Sub

    Friend Sub SetWorking(value As Boolean)
        If _working = value Then Return
        _working = value
        UpdateAccessibleStatus()
        SetSpotlight(Nothing)
        InvalidateGlass()
    End Sub

    Private Sub UpdateAccessibleStatus()
        Dim info = If(_working, L10n.T("Spegnimento in corso", "Shutting down"),
                      If(_presence = DevicePresence.Online, L10n.T("Online", "Online"),
                         If(_presence = DevicePresence.Offline, L10n.T("Non raggiungibile", "Unreachable"),
                            L10n.T("In verifica", "Checking"))))
        AccessibleDescription = _endpoint & ". " & _badge & ". " & info & ". " &
            L10n.T("Per riordinare, trascina la maniglia o usa le frecce.", "To reorder, drag the grip or use the arrow keys.")
    End Sub

    Friend Sub SetPresence(value As DevicePresence)
        If _presence = value Then Return
        _presence = value
        UpdateAccessibleStatus()
        If value = DevicePresence.Offline Then SetSpotlight(Nothing)
        InvalidateGlass()
    End Sub

    Friend Sub PulsePresence(value As Single)
        If Not _working AndAlso (_presence <> DevicePresence.Online OrElse Math.Abs(_presencePulse - value) < 0.045F) Then Return
        _presencePulse = value
        Dim area = GetDot()
        area.Inflate(LogicalToDeviceUnits(6), LogicalToDeviceUnits(6))
        Invalidate(area)
    End Sub

    Private Function GetDot() As Rectangle
        Dim cols = GetColumnWidths()
        Dim rows = GetRowHeights()
        If cols.Length = 0 OrElse rows.Length = 0 Then Return Rectangle.Empty
        Dim diameter = LogicalToDeviceUnits(7)
        Return New Rectangle(Padding.Left + cols(0) + LogicalToDeviceUnits(3),
                             Padding.Top + (rows(0) - diameter) \ 2, diameter, diameter)
    End Function

    Private Sub PaintPresence(g As Graphics)
        Dim area = GetDot()
        If area.IsEmpty Then Return
        If _working Then
            area.Inflate(LogicalToDeviceUnits(2), LogicalToDeviceUnits(2))
            Dim state = g.Save()
            Try
                g.SmoothingMode = SmoothingMode.AntiAlias
                Dim ink = If(SystemInformation.HighContrast, SystemColors.ControlLightLight,
                             If(_light, Color.FromArgb(53, 78, 82), Color.FromArgb(194, 214, 218)))
                Using track As New Pen(Color.FromArgb(65, ink), LogicalToDeviceUnits(2)),
                      arc As New Pen(ink, LogicalToDeviceUnits(2)) With {.StartCap = LineCap.Round, .EndCap = LineCap.Round}
                    g.DrawEllipse(track, area)
                    g.DrawArc(arc, area, CSng((Environment.TickCount64 Mod 900) * 0.4), 238)
                End Using
            Finally
                g.Restore(state)
            End Try
            Return
        End If
        Dim online = _presence = DevicePresence.Online
        Dim dotColor = If(online, If(_light, Color.FromArgb(0, 133, 87), Color.FromArgb(108, 249, 167)),
            If(_presence = DevicePresence.Offline, If(_light, Color.FromArgb(181, 56, 61), Color.FromArgb(255, 128, 132)),
               If(_light, Color.FromArgb(99, 114, 118), Color.FromArgb(173, 186, 190))))
        Dim oldMode = g.SmoothingMode
        g.SmoothingMode = SmoothingMode.AntiAlias
        If online AndAlso Not SystemInformation.HighContrast Then
            Dim halo = area
            halo.Inflate(LogicalToDeviceUnits(4), LogicalToDeviceUnits(4))
            Using tint As New SolidBrush(Color.FromArgb(CInt(24 + _presencePulse * 65), dotColor))
                g.FillEllipse(tint, halo)
            End Using
        End If
        Using fill As New SolidBrush(dotColor)
            g.FillEllipse(fill, area)
        End Using
        g.SmoothingMode = oldMode
    End Sub


    Friend Sub SetLight(value As Boolean)
        _light = value
        Invalidate(True)
    End Sub

    Public Sub New()
        SetStyle(ControlStyles.SupportsTransparentBackColor Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.AllPaintingInWmPaint Or ControlStyles.ResizeRedraw Or ControlStyles.Selectable, True)
        TabStop = True
        BackColor = Color.Transparent
    End Sub

    Friend Sub SetSelected(value As Boolean)
        If value = _selectionActive Then Return
        _selectionActive = value
        Invalidate(True)
    End Sub

    ' Install only on the card's subtree. No polling, screen capture, or global mouse hooks.
    Public Sub ConnectHover()
        BindHover(Me)
    End Sub

    Private Sub BindHover(control As Control)
        AddHandler control.MouseMove, Sub(sender, args) SetSpotlight(PointToClient(control.PointToScreen(args.Location)))
        AddHandler control.MouseEnter, Sub() SetSpotlight(PointToClient(Cursor.Position))
        AddHandler control.MouseLeave, Sub()
                                          If Not ClientRectangle.Contains(PointToClient(Cursor.Position)) Then SetSpotlight(Nothing)
                                      End Sub
        For Each child As Control In control.Controls
            BindHover(child)
        Next
    End Sub

    Friend Sub SetSpotlight(location As Point?)
        If SystemInformation.HighContrast OrElse _working OrElse _presence = DevicePresence.Offline OrElse Not Enabled OrElse
            (location.HasValue AndAlso Not ClientRectangle.Contains(location.Value)) Then location = Nothing
        If Nullable.Equals(_spotlight, location) Then Return
        _spotlight = location
        InvalidateGlass()
    End Sub

    Protected Overrides Sub OnEnabledChanged(e As EventArgs)
        MyBase.OnEnabledChanged(e)
        If Not Enabled Then SetSpotlight(Nothing)
    End Sub

    Private Sub InvalidateGlass()
        Invalidate()
        For Each child As Control In Controls
            If TypeOf child Is GlassCheckBox Then child.Invalidate()
        Next
    End Sub

    Friend Sub PaintChildBackdrop(g As Graphics, location As Point)
        Dim state = g.Save()
        Try
            g.TranslateTransform(-location.X, -location.Y)
            PaintBackdrop(g)
        Finally
            g.Restore(state)
        End Try
    End Sub

    Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
        PaintBackdrop(e.Graphics)
    End Sub

    Private Sub PaintBackdrop(g As Graphics)
        Using surrounding As New SolidBrush(If(Parent Is Nothing, SystemColors.Control, Parent.BackColor))
            g.FillRectangle(surrounding, ClientRectangle)
        End Using
        If ClientSize.Width < 2 OrElse ClientSize.Height < 2 Then Return
        If SystemInformation.HighContrast Then
            g.FillRectangle(SystemBrushes.ControlDarkDark, ClientRectangle)
            g.DrawRectangle(SystemPens.Highlight, 0, 0, Width - 1, Height - 1)
            Return
        End If
        Dim state = g.Save()
        Try
            g.SmoothingMode = SmoothingMode.AntiAlias
            Dim bounds As New Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1)
            Dim offline = _working OrElse _presence = DevicePresence.Offline
            Dim hovered = _spotlight.HasValue AndAlso Not offline
            Using shape = RoundCorners(bounds, Math.Min(LogicalToDeviceUnits(13), bounds.Height \ 2)),
                  baseFill As New LinearGradientBrush(bounds, If(offline, If(_light, Color.FromArgb(231, 234, 232), Color.FromArgb(46, 51, 56)), If(_light, Color.White, Color.FromArgb(43, 61, 70))), If(offline, If(_light, Color.FromArgb(216, 223, 219), Color.FromArgb(36, 43, 49)), If(_light, Color.FromArgb(224, 242, 235), Color.FromArgb(24, 39, 49))), LinearGradientMode.ForwardDiagonal)
                g.FillPath(baseFill, shape)
                If hovered Then
                    Dim clipping = g.Save()
                    g.SetClip(shape, CombineMode.Intersect)
                    Dim pt = _spotlight.Value
                    Dim radius As Integer = LogicalToDeviceUnits(125)
                    Using haloPath As New GraphicsPath()
                        haloPath.AddEllipse(pt.X - radius, pt.Y - radius, radius * 2, radius * 2)
                        Using halo As New PathGradientBrush(haloPath) With {
                            .CenterPoint = New PointF(pt.X, pt.Y),
                            .CenterColor = If(_light, Color.FromArgb(125, 103, 207, 194), Color.FromArgb(96, 116, 234, 224)),
                            .SurroundColors = {Color.FromArgb(0, 63, 180, 193)}
                        }
                            g.FillPath(halo, haloPath)
                        End Using
                    End Using
                    g.Restore(clipping)
                End If
                Dim edge = If(_selectionActive, If(_light, Color.FromArgb(0, 111, 92), Color.FromArgb(106, 230, 190)),
                              If(hovered, If(_light, Color.FromArgb(71, 154, 151), Color.FromArgb(122, 184, 197)), If(_light, Color.FromArgb(156, 195, 188), Color.FromArgb(79, 111, 121))))
                Using outline As New Pen(edge, 1)
                    g.DrawPath(outline, shape)
                End Using
            End Using
        Finally
            g.Restore(state)
        End Try
    End Sub

    Private Shared Function RoundCorners(r As Rectangle, radius As Integer) As GraphicsPath
        Dim path As New GraphicsPath()
        If radius < 2 OrElse r.Width < 2 * radius Then
            path.AddRectangle(r)
            Return path
        End If
        Dim d = 2 * radius
        path.AddArc(r.Left, r.Top, d, d, 180, 90)
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90)
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90)
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90)
        path.CloseFigure()
        Return path
    End Function
End Class

Friend NotInheritable Class GlassCheckBox
    Inherits CheckBox

    Public Sub New()
        SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                 ControlStyles.OptimizedDoubleBuffer Or ControlStyles.Opaque, True)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        DirectCast(Parent, GlassCard).PaintChildBackdrop(e.Graphics, Location)
        Dim d = Math.Min(Width - 2, Math.Min(Height - 2, LogicalToDeviceUnits(13)))
        If d < 4 Then Return
        Dim rect As New Rectangle((Width - d) \ 2, (Height - d) \ 2, d, d)
        Dim ink = If(Enabled, ForeColor, SystemColors.GrayText)
        Dim g = e.Graphics
        g.SmoothingMode = SmoothingMode.AntiAlias
        Using border As New Pen(ink, 1)
            g.DrawRectangle(border, rect)
        End Using
        If Checked Then
            Using stroke As New Pen(ink, Math.Max(1.4F, CSng(LogicalToDeviceUnits(1)))) With {.LineJoin = LineJoin.Round}
                g.DrawLines(stroke, {New PointF(rect.Left + d * 0.21F, rect.Top + d * 0.52F),
                                     New PointF(rect.Left + d * 0.43F, rect.Top + d * 0.73F),
                                     New PointF(rect.Left + d * 0.82F, rect.Top + d * 0.28F)})
            End Using
        End If
        If Focused AndAlso ShowFocusCues Then ControlPaint.DrawFocusRectangle(g, ClientRectangle)
    End Sub
End Class

Friend Enum CardActionKind
    Remove
    Edit
    Ssh
End Enum

Friend NotInheritable Class CardActionButton
    Inherits Button

    Private ReadOnly _kind As CardActionKind

    Public Sub New(kind As CardActionKind)
        _kind = kind
        FlatStyle = FlatStyle.Flat
        UseVisualStyleBackColor = False
        Cursor = Cursors.Hand
        SetStyle(ControlStyles.OptimizedDoubleBuffer, True)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Dim g = e.Graphics
        Dim state = g.Save()
        Try
            Dim d As Single = Math.Min(LogicalToDeviceUnits(15), Math.Min(ClientSize.Width, ClientSize.Height) - LogicalToDeviceUnits(5))
            If d < 4 Then Return
            g.TranslateTransform((ClientSize.Width - d) / 2.0F, (ClientSize.Height - d) / 2.0F)
            g.ScaleTransform(d / 16.0F, d / 16.0F)
            g.SmoothingMode = SmoothingMode.AntiAlias
            Using p As New Pen(If(Enabled, ForeColor, SystemColors.GrayText), 1.6F) With {
                .StartCap = LineCap.Round, .EndCap = LineCap.Round, .LineJoin = LineJoin.Round
            }
                Select Case _kind
                    Case CardActionKind.Remove
                        g.DrawLine(p, 4, 4, 12, 12)
                        g.DrawLine(p, 4, 12, 12, 4)
                    Case CardActionKind.Edit
                        g.DrawPolygon(p, {New Point(2, 14), New Point(3, 10), New Point(11, 2),
                                          New Point(14, 5), New Point(6, 13)})
                        g.DrawLine(p, 9, 4, 12, 7)
                    Case CardActionKind.Ssh
                        g.DrawEllipse(p, 8, 2, 6, 6)
                        g.DrawLines(p, {New Point(9, 7), New Point(2, 14), New Point(5, 14),
                                        New Point(8, 11), New Point(8, 9)})
                End Select
            End Using
        Finally
            g.Restore(state)
        End Try
    End Sub
End Class
