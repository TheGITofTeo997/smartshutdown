Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>Device-card finish. Paint-only: it does not change hit targets or device state.</summary>
Friend NotInheritable Class GlassCard
    Inherits TableLayoutPanel

    Private _spotlight As Point?
    Private _selectionActive As Boolean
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
        AccessibleDescription = endpoint & ". " & badge
        Invalidate()
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Dim cols = GetColumnWidths()
        Dim rows = GetRowHeights()
        If rows.Length < 3 OrElse cols.Length < 3 Then Return
        Dim x = Padding.Left + cols(0)
        Dim y = Padding.Top
        Dim textWidth = cols(1) + cols(2)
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
                e.Graphics.DrawImage(_deviceIcon, New Rectangle(left, top, iw, ih))
                e.Graphics.InterpolationMode = oldInterpolation
            End If
        End If
        Dim ink = If(_light, Color.FromArgb(23, 48, 52), Color.FromArgb(235, 243, 249))
        Dim muted = If(_light, Color.FromArgb(55, 80, 83), Color.FromArgb(157, 176, 191))
        Dim accent = If(_light, Color.FromArgb(0, 103, 84), Color.FromArgb(106, 230, 190))
        If SystemInformation.HighContrast Then
            ink = SystemColors.ControlLightLight
            muted = ink
            accent = ink
        End If
        Const flags As TextFormatFlags = TextFormatFlags.EndEllipsis Or TextFormatFlags.SingleLine Or
            TextFormatFlags.VerticalCenter Or TextFormatFlags.NoPrefix Or TextFormatFlags.PreserveGraphicsClipping
        TextRenderer.DrawText(e.Graphics, _deviceName, _titleFont, New Rectangle(x, y, cols(1), rows(0)), ink, flags)
        y += rows(0)
        TextRenderer.DrawText(e.Graphics, _endpoint, _metaFont, New Rectangle(x, y, textWidth, rows(1)), muted, flags)
        y += rows(1)
        TextRenderer.DrawText(e.Graphics, _badge, _badgeFont, New Rectangle(x, y, textWidth, rows(2)), If(_ready, accent, muted), flags)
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
    Friend Sub SetLight(value As Boolean)
        _light = value
        Invalidate(True)
    End Sub

    Public Sub New()
        SetStyle(ControlStyles.SupportsTransparentBackColor Or ControlStyles.OptimizedDoubleBuffer Or
                 ControlStyles.AllPaintingInWmPaint Or ControlStyles.ResizeRedraw, True)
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
        If SystemInformation.HighContrast OrElse Not Enabled OrElse
            (location.HasValue AndAlso Not ClientRectangle.Contains(location.Value)) Then location = Nothing
        If Nullable.Equals(_spotlight, location) Then Return
        _spotlight = location
        Invalidate()
    End Sub

    Protected Overrides Sub OnEnabledChanged(e As EventArgs)
        MyBase.OnEnabledChanged(e)
        If Not Enabled Then SetSpotlight(Nothing)
    End Sub

    Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
        MyBase.OnPaintBackground(e)
        If ClientSize.Width < 2 OrElse ClientSize.Height < 2 Then Return
        If SystemInformation.HighContrast Then
            e.Graphics.FillRectangle(SystemBrushes.ControlDarkDark, ClientRectangle)
            e.Graphics.DrawRectangle(SystemPens.Highlight, 0, 0, Width - 1, Height - 1)
            Return
        End If
        Dim g = e.Graphics
        Dim state = g.Save()
        Try
            g.SmoothingMode = SmoothingMode.AntiAlias
            Dim bounds As New Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1)
            Dim hovered = _spotlight.HasValue
            Using shape = RoundCorners(bounds, Math.Min(LogicalToDeviceUnits(13), bounds.Height \ 2)),
                  baseFill As New LinearGradientBrush(bounds, If(_light, Color.White, Color.FromArgb(43, 61, 70)), If(_light, Color.FromArgb(224, 242, 235), Color.FromArgb(24, 39, 49)), LinearGradientMode.ForwardDiagonal)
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

Friend NotInheritable Class ReorderGrip
    Inherits Button

    Public Sub New()
        FlatStyle = FlatStyle.Flat
        UseVisualStyleBackColor = False
        FlatAppearance.BorderSize = 0
        FlatAppearance.MouseDownBackColor = Color.Transparent
        FlatAppearance.MouseOverBackColor = Color.Transparent
        BackColor = Color.Transparent
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim eGraphics = e.Graphics
        eGraphics.SmoothingMode = SmoothingMode.AntiAlias
        Dim x = ClientSize.Width \ 2
        Dim y = ClientSize.Height \ 2
        Using pen As New Pen(ForeColor, Math.Max(1.0F, CSng(LogicalToDeviceUnits(1)))) With {
            .StartCap = LineCap.Round, .EndCap = LineCap.Round
        }
            For i = -1 To 1
                Dim dy = LogicalToDeviceUnits(4) * i
                eGraphics.DrawLine(pen, x - LogicalToDeviceUnits(5), y + dy, x + LogicalToDeviceUnits(5), y + dy)
            Next
        End Using
        If Focused AndAlso ShowFocusCues Then
            Dim area = Rectangle.Inflate(ClientRectangle, -2, -2)
            If area.Width > 0 AndAlso area.Height > 0 Then ControlPaint.DrawFocusRectangle(eGraphics, area)
        End If
    End Sub
End Class
