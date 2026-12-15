Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Linq
Imports System.Windows.Forms

Friend Module DeviceReorder
    Public Sub BindCard(card As GlassCard, list As FlowLayoutPanel, move As Action(Of Guid, Guid?, Boolean))
        Dim handle As Control = card
        Dim start As Point? = Nothing
        Dim offset As Point
        Dim preview As CardPreview = Nothing
        Dim scrollTimer As New Timer With {.Interval = 45}
        Dim reset As Action = Sub()
                                  start = Nothing
                                  scrollTimer.Stop()
                                  If preview IsNot Nothing Then
                                      preview.Dispose()
                                      preview = Nothing
                                  End If
                                  If handle.Capture Then handle.Capture = False
                              End Sub

        AddHandler card.Disposed, Sub()
                                      reset()
                                      scrollTimer.Dispose()
                                  End Sub
        AddHandler scrollTimer.Tick, Sub()
                                         If preview Is Nothing Then Return
                                         Dim p = list.PointToClient(Cursor.Position)
                                         If Not list.ClientRectangle.Contains(p) Then Return
                                         Dim edge = list.LogicalToDeviceUnits(24)
                                         Dim direction = If(p.Y < edge, -1, If(p.Y >= list.ClientSize.Height - edge, 1, 0))
                                         If direction <> 0 Then
                                             list.AutoScrollPosition = New Point(0, Math.Max(0, -list.AutoScrollPosition.Y + direction * list.LogicalToDeviceUnits(12)))
                                         End If
                                     End Sub
        AddHandler handle.MouseDown, Sub(sender, e)
                                         If e.Button <> MouseButtons.Left OrElse Not TypeOf card.Tag Is Guid OrElse
                                            Not card.GripBounds.Contains(e.Location) Then Return
                                         handle.Focus()
                                         Dim screenPoint = handle.PointToScreen(e.Location)
                                         start = screenPoint
                                         offset = card.PointToClient(screenPoint)
                                         handle.Capture = True
                                     End Sub
        AddHandler handle.MouseCaptureChanged, Sub()
                                                  If Not handle.Capture Then reset()
                                              End Sub
        AddHandler handle.MouseMove, Sub(sender, e)
                                         If Not start.HasValue OrElse e.Button <> MouseButtons.Left Then Return
                                         Dim p = handle.PointToScreen(e.Location)
                                         If preview Is Nothing Then
                                             Dim threshold = SystemInformation.DragSize
                                             If Math.Abs(p.X - start.Value.X) < Math.Max(1, threshold.Width \ 2) AndAlso
                                                Math.Abs(p.Y - start.Value.Y) < Math.Max(1, threshold.Height \ 2) Then Return
                                             Dim owner = card.FindForm()
                                             If owner Is Nothing Then Return
                                             Dim snapshot As New Bitmap(card.Width, card.Height, PixelFormat.Format24bppRgb)
                                             Try
                                                 card.SetSpotlight(Nothing)
                                                 card.DrawToBitmap(snapshot, New Rectangle(Point.Empty, card.Size))
                                                 preview = New CardPreview(snapshot, p - New Size(offset))
                                                 preview.Show(owner)
                                                 scrollTimer.Start()
                                             Catch
                                                 snapshot.Dispose()
                                                 reset()
                                                 Throw
                                             End Try
                                         End If
                                         preview.Location = p - New Size(offset)
                                     End Sub
        AddHandler handle.MouseUp, Sub(sender, e)
                                       If e.Button <> MouseButtons.Left Then Return
                                       Dim dropped = preview IsNot Nothing
                                       Dim p = list.PointToClient(handle.PointToScreen(e.Location))
                                       reset()
                                       If dropped AndAlso list.ClientRectangle.Contains(p) Then
                                           DropCard(list, p, DirectCast(card.Tag, Guid), move)
                                       End If
                                   End Sub
        AddHandler handle.KeyDown, Sub(sender, e)
                                       If e.KeyCode = Keys.Escape AndAlso start.HasValue Then
                                           reset()
                                           e.Handled = True
                                           e.SuppressKeyPress = True
                                           Return
                                       End If
                                       If e.KeyCode <> Keys.Left AndAlso e.KeyCode <> Keys.Right AndAlso
                                          e.KeyCode <> Keys.Up AndAlso e.KeyCode <> Keys.Down Then Return
                                       If Not TypeOf card.Tag Is Guid Then Return
                                       Dim cards = list.Controls.Cast(Of Control)().Where(Function(c) TypeOf c.Tag Is Guid).ToList()
                                       Dim after = e.KeyCode = Keys.Right OrElse e.KeyCode = Keys.Down
                                       Dim nextIndex = cards.IndexOf(card) + If(after, 1, -1)
                                       e.Handled = True
                                       e.SuppressKeyPress = True
                                       If nextIndex >= 0 AndAlso nextIndex < cards.Count Then
                                           reset()
                                           move(DirectCast(card.Tag, Guid), DirectCast(cards(nextIndex).Tag, Guid), after)
                                       End If
                                   End Sub
    End Sub

    Private Sub DropCard(list As FlowLayoutPanel, point As Point, source As Guid, move As Action(Of Guid, Guid?, Boolean))
        Dim target As Guid? = Nothing
        Dim after = True
        Dim closest = Integer.MaxValue
        For Each card As Control In list.Controls
            If Not TypeOf card.Tag Is Guid OrElse Not card.Visible Then Continue For
            Dim bounds = card.Bounds
            Dim gap = list.LogicalToDeviceUnits(5)
            If point.Y < bounds.Top - gap OrElse point.Y > bounds.Bottom + gap Then Continue For
            Dim distance = Math.Max(0, Math.Max(bounds.Left - point.X, point.X - bounds.Right))
            If distance >= closest Then Continue For
            closest = distance
            target = DirectCast(card.Tag, Guid)
            after = point.X >= bounds.Left + bounds.Width \ 2
        Next
        If Not target.HasValue OrElse target.Value <> source Then move(source, target, after)
    End Sub

    Private NotInheritable Class CardPreview
        Inherits Form

        Private ReadOnly _image As Bitmap

        Public Sub New(image As Bitmap, initialLocation As Point)
            _image = image
            Name = "DragCardPreview"
            FormBorderStyle = FormBorderStyle.None
            ShowInTaskbar = False
            StartPosition = FormStartPosition.Manual
            AutoScaleMode = AutoScaleMode.None
            ClientSize = image.Size
            Location = initialLocation
            Opacity = 0.9
            DoubleBuffered = True
        End Sub

        Protected Overrides ReadOnly Property ShowWithoutActivation As Boolean
            Get
                Return True
            End Get
        End Property

        Protected Overrides ReadOnly Property CreateParams As CreateParams
            Get
                Dim cp = MyBase.CreateParams
                cp.ExStyle = cp.ExStyle Or &H8000080 Or &H20
                Return cp
            End Get
        End Property

        Protected Overrides Sub OnPaint(e As PaintEventArgs)
            e.Graphics.DrawImageUnscaled(_image, Point.Empty)
        End Sub

        Protected Overrides Sub Dispose(disposing As Boolean)
            If disposing Then _image.Dispose()
            MyBase.Dispose(disposing)
        End Sub
    End Class

    Public Function Reordered(devices As IEnumerable(Of DeviceDefinition), source As Guid, target As Guid?, after As Boolean) As List(Of DeviceDefinition)
        Dim items = devices.ToList()
        Dim sourceIndex = items.FindIndex(Function(d) d.Id = source)
        If sourceIndex < 0 OrElse (target.HasValue AndAlso
            (target.Value = source OrElse Not items.Any(Function(d) d.Id = target.Value))) Then Return items
        Dim entry = items(sourceIndex)
        items.RemoveAt(sourceIndex)
        Dim index = If(target.HasValue, items.FindIndex(Function(d) d.Id = target.Value) + If(after, 1, 0), items.Count)
        items.Insert(index, entry)
        Return items
    End Function
End Module