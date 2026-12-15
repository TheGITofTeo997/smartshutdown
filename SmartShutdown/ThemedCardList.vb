
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>Retains the native scrolling viewport and replaces only the painted scrollbar and its pointer input.</summary>
Friend NotInheritable Class ThemedCardList
    Inherits FlowLayoutPanel

    Private _bar As TrackOverlay
    Private _refreshing As Boolean

    Friend Function WrapWithTrack() As Control
        Dim viewport As New Panel With {.Dock = DockStyle.Fill, .Margin = New Padding(0)}
        viewport.Controls.Add(Me)
        _bar = New TrackOverlay(Me) With {.Visible = False}
        viewport.Controls.Add(_bar)
        _bar.BringToFront()
        AddHandler LocationChanged, Sub() RefreshTrack()
        AddHandler ClientSizeChanged, Sub() RefreshTrack()
        AddHandler BackColorChanged, Sub() RefreshTrack()
        AddHandler EnabledChanged, Sub() RefreshTrack()
        Return viewport
    End Function

    Friend Sub RefreshTrack()
        If _refreshing OrElse _bar Is Nothing OrElse _bar.IsDisposed OrElse Not IsHandleCreated Then Return
        _refreshing = True
        Try
            Dim strip = Width - ClientSize.Width
            Dim showTrack = VerticalScroll.Visible AndAlso strip > 0 AndAlso ClientSize.Height > 0
            If showTrack Then
                _bar.SetBounds(Left + ClientSize.Width, Top, strip, ClientSize.Height)
                _bar.BackColor = BackColor
                _bar.Enabled = Enabled
            End If
            If showTrack <> _bar.Visible Then _bar.Visible = showTrack
            If showTrack Then _bar.RefreshState()
        Finally
            _refreshing = False
        End Try
    End Sub

    Protected Overrides Sub WndProc(ByRef m As Message)
        MyBase.WndProc(m)
        Select Case m.Msg
            Case &HF, &H47, &H85, &H115, &H20A ' paint, resize, native nonclient redraw, scroll and wheel
                RefreshTrack()
        End Select
    End Sub

    Protected Overrides Sub OnLayout(levent As LayoutEventArgs)
        MyBase.OnLayout(levent)
        RefreshTrack()
    End Sub

    Private NotInheritable Class TrackOverlay
        Inherits Control

        Private ReadOnly _owner As ThemedCardList
        Private _thumb As Rectangle
        Private _grab As Integer = -1
        Private _hover As Boolean
        Private _wheelDelta As Integer

        Public Sub New(owner As ThemedCardList)
            _owner = owner
            SetStyle(ControlStyles.UserPaint Or ControlStyles.AllPaintingInWmPaint Or
                     ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
            SetStyle(ControlStyles.Selectable, False)
            TabStop = False
            AccessibleName = L10n.T("Scorri dispositivi", "Scroll devices")
            AccessibleRole = AccessibleRole.ScrollBar
        End Sub

        Private ReadOnly Property MaxOffset As Integer
            Get
                Return Math.Max(0, _owner.DisplayRectangle.Height - _owner.ClientSize.Height)
            End Get
        End Property

        Friend Sub RefreshState()
            Dim inset = LogicalToDeviceUnits(3)
            Dim room = Math.Max(0, Height - inset * 2)
            Dim maximum = MaxOffset
            Dim thumbHeight = If(maximum = 0, room,
                Math.Min(room, Math.Max(LogicalToDeviceUnits(22), CInt(Math.Round(CDbl(room) * _owner.ClientSize.Height / (maximum + _owner.ClientSize.Height))))))
            Dim offset = If(maximum = 0, 0, CInt(Math.Round(CDbl(room - thumbHeight) * Math.Clamp(-_owner.AutoScrollPosition.Y, 0, maximum) / maximum)))
            Dim w = Math.Min(Width, LogicalToDeviceUnits(7))
            Dim nextThumb = New Rectangle((Width - w) \ 2, inset + offset, w, thumbHeight)
            If nextThumb <> _thumb Then
                _thumb = nextThumb
                Invalidate()
            End If
        End Sub

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            If _thumb.Width <= 0 OrElse _thumb.Height <= 0 Then Return
            Dim light = BackColor.GetBrightness() > 0.6F
            Dim strong = _hover OrElse _grab >= 0
            Dim tint = If(SystemInformation.HighContrast, SystemColors.WindowText,
                       If(light, If(strong, Color.FromArgb(43, 112, 99), Color.FromArgb(109, 145, 137)),
                                 If(strong, Color.FromArgb(106, 230, 190), Color.FromArgb(77, 117, 121))))
            Dim diameter = Math.Min(_thumb.Width, _thumb.Height)
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
            Using fill As New SolidBrush(tint), outline As New GraphicsPath()
                outline.AddArc(_thumb.Left, _thumb.Top, diameter, diameter, 180, 180)
                outline.AddArc(_thumb.Left, _thumb.Bottom - diameter, diameter, diameter, 0, 180)
                outline.CloseFigure()
                e.Graphics.FillPath(fill, outline)
            End Using
        End Sub

        Protected Overrides Sub OnMouseDown(e As MouseEventArgs)
            MyBase.OnMouseDown(e)
            If e.Button <> MouseButtons.Left OrElse MaxOffset = 0 Then Return
            If e.Y >= _thumb.Top AndAlso e.Y < _thumb.Bottom Then
                _grab = e.Y - _thumb.Top
                Capture = True
                Invalidate()
            Else
                ScrollTo(-_owner.AutoScrollPosition.Y + If(e.Y < _thumb.Top, -1, 1) * _owner.ClientSize.Height)
            End If
        End Sub

        Protected Overrides Sub OnMouseMove(e As MouseEventArgs)
            MyBase.OnMouseMove(e)
            If Not _hover Then
                _hover = True
                Invalidate()
            End If
            If _grab < 0 Then Return
            Dim inset = LogicalToDeviceUnits(3)
            Dim travel = Height - inset * 2 - _thumb.Height
            If travel > 0 Then ScrollTo(CInt(Math.Round(CDbl(Math.Clamp(e.Y - inset - _grab, 0, travel)) * MaxOffset / travel)))
        End Sub

        Protected Overrides Sub OnMouseLeave(e As EventArgs)
            MyBase.OnMouseLeave(e)
            _hover = False
            Invalidate()
        End Sub

        Protected Overrides Sub OnMouseUp(e As MouseEventArgs)
            MyBase.OnMouseUp(e)
            If e.Button = MouseButtons.Left Then Capture = False
        End Sub

        Protected Overrides Sub OnMouseCaptureChanged(e As EventArgs)
            MyBase.OnMouseCaptureChanged(e)
            _grab = -1
            Invalidate()
        End Sub

        Protected Overrides Sub OnMouseWheel(e As MouseEventArgs)
            MyBase.OnMouseWheel(e)
            _wheelDelta += e.Delta
            Dim clicks = _wheelDelta \ SystemInformation.MouseWheelScrollDelta
            _wheelDelta -= clicks * SystemInformation.MouseWheelScrollDelta
            Dim lines = SystemInformation.MouseWheelScrollLines
            If clicks <> 0 AndAlso lines <> 0 Then
                Dim stepSize = If(lines < 0, _owner.ClientSize.Height, lines * LogicalToDeviceUnits(16))
                ScrollTo(-_owner.AutoScrollPosition.Y - clicks * stepSize)
            End If
        End Sub

        Private Sub ScrollTo(offset As Integer)
            _owner.AutoScrollPosition = New Point(0, Math.Clamp(offset, 0, MaxOffset))
            RefreshState()
        End Sub
    End Class
End Class
