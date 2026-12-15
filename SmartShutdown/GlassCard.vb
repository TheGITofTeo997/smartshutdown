Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>Device-card finish. Paint-only: it does not change hit targets or device state.</summary>
Friend NotInheritable Class GlassCard
    Inherits TableLayoutPanel

    Private _spotlight As Point?
    Private _selectionActive As Boolean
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
        Invalidate(True)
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
