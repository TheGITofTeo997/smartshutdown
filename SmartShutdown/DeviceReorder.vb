Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Linq
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

Friend Module DeviceReorder
    Private Const FormatKey As String = "SmartShutdown.DeviceReorder.v1"

    Public Sub BindList(list As FlowLayoutPanel, move As Action(Of Guid, Guid?, Boolean))
        BindDrop(list, list, move)
    End Sub

    Public Sub BindCard(card As Control, handle As Control, list As FlowLayoutPanel, move As Action(Of Guid, Guid?, Boolean))
        BindTree(card, list, move)
        Dim origin As Point? = Nothing
        AddHandler handle.MouseDown, Sub(sender, e)
                                         If e.Button = MouseButtons.Left Then origin = e.Location
                                     End Sub
        AddHandler handle.MouseUp, Sub() origin = Nothing
        AddHandler handle.MouseMove, Sub(sender, e)
                                         If Not origin.HasValue OrElse e.Button <> MouseButtons.Left Then Return
                                         Dim drag = SystemInformation.DragSize
                                         If Math.Abs(e.X - origin.Value.X) < Math.Max(1, drag.Width \ 2) AndAlso
                                             Math.Abs(e.Y - origin.Value.Y) < Math.Max(1, drag.Height \ 2) Then Return
                                         origin = Nothing
                                         If Not TypeOf card.Tag Is Guid Then Return
                                         Dim data As New DataObject()
                                         data.SetData(FormatKey, False, CStr(card.Tag.ToString()))
                                         StartDrag(card, handle, data, e.Location)
                                     End Sub
        AddHandler handle.KeyDown, Sub(sender, e)
                                       If e.KeyCode <> Keys.Left AndAlso e.KeyCode <> Keys.Right AndAlso
                                          e.KeyCode <> Keys.Up AndAlso e.KeyCode <> Keys.Down Then Return
                                       If Not TypeOf card.Tag Is Guid Then Return
                                       Dim cards = list.Controls.Cast(Of Control)().Where(Function(c) TypeOf c.Tag Is Guid).ToList()
                                       Dim after = e.KeyCode = Keys.Right OrElse e.KeyCode = Keys.Down
                                       Dim nextIndex = cards.IndexOf(card) + If(after, 1, -1)
                                       e.Handled = True
                                       e.SuppressKeyPress = True
                                       If nextIndex >= 0 AndAlso nextIndex < cards.Count Then
                                           move(DirectCast(card.Tag, Guid), DirectCast(cards(nextIndex).Tag, Guid), after)
                                       End If
                                   End Sub
    End Sub

    Private Sub StartDrag(card As Control, handle As Control, data As DataObject, pointer As Point)
        Dim cardPoint = card.PointToClient(handle.PointToScreen(pointer))
        Using preview = CaptureDragPreview(card)
            If preview Is Nothing Then
                handle.DoDragDrop(data, DragDropEffects.Move)
                Return
            End If

            Dim hotspot As New Point(Math.Clamp(cardPoint.X, 0, preview.Width - 1),
                                     Math.Clamp(cardPoint.Y, 0, preview.Height - 1))
            handle.DoDragDrop(data, DragDropEffects.Move, preview, hotspot, False)
        End Using
    End Sub

    Private Function CaptureDragPreview(card As Control) As Bitmap
        If card.Width <= 0 OrElse card.Height <= 0 Then Return Nothing
        Dim preview As Bitmap = Nothing
        Try
            ' Native control rendering can leave the alpha bytes unset. Capture RGB first,
            ' then copy to straight-alpha ARGB for the WinForms drag-image API.
            Using snapshot As New Bitmap(card.Width, card.Height, PixelFormat.Format24bppRgb)
                card.DrawToBitmap(snapshot, New Rectangle(Point.Empty, snapshot.Size))
                preview = New Bitmap(snapshot.Width, snapshot.Height, PixelFormat.Format32bppArgb)
                Using surface = Graphics.FromImage(preview)
                    surface.DrawImageUnscaled(snapshot, Point.Empty)
                End Using
            End Using
            Return preview
        Catch ex As Exception When TypeOf ex Is ArgumentException OrElse TypeOf ex Is InvalidOperationException OrElse
                                   TypeOf ex Is ExternalException OrElse TypeOf ex Is OutOfMemoryException
            preview?.Dispose()
            Return Nothing
        End Try
    End Function

    Private Sub BindTree(control As Control, list As FlowLayoutPanel, move As Action(Of Guid, Guid?, Boolean))
        BindDrop(control, list, move)
        For Each child As Control In control.Controls
            BindTree(child, list, move)
        Next
    End Sub

    Private Sub BindDrop(control As Control, list As FlowLayoutPanel, move As Action(Of Guid, Guid?, Boolean))
        control.AllowDrop = True
        AddHandler control.DragEnter, Sub(sender, e) UpdateEffect(e)
        AddHandler control.DragOver, Sub(sender, e) UpdateEffect(e)
        AddHandler control.DragDrop, Sub(sender, e)
                                         Dim source As Guid
                                         If Not TrySource(e, source) Then Return
                                         Dim point = list.PointToClient(New Point(e.X, e.Y))
                                         Dim target As Guid? = Nothing
                                         Dim after = True
                                         Dim closest = Integer.MaxValue
                                         For Each card As Control In list.Controls
                                             If Not TypeOf card.Tag Is Guid OrElse Not card.Visible Then Continue For
                                             Dim bounds = card.Bounds
                                             If point.Y < bounds.Top - 5 OrElse point.Y > bounds.Bottom + 5 Then Continue For
                                             Dim distance = Math.Max(0, Math.Max(bounds.Left - point.X, point.X - bounds.Right))
                                             If distance >= closest Then Continue For
                                             closest = distance
                                             target = DirectCast(card.Tag, Guid)
                                             after = point.X >= bounds.Left + bounds.Width \ 2
                                         Next
                                         If Not target.HasValue OrElse target.Value <> source Then move(source, target, after)
                                     End Sub
    End Sub

    Private Sub UpdateEffect(e As DragEventArgs)
        Dim ignored As Guid
        e.Effect = If(TrySource(e, ignored), DragDropEffects.Move, DragDropEffects.None)
    End Sub

    Private Function TrySource(e As DragEventArgs, ByRef id As Guid) As Boolean
        If e.Data Is Nothing OrElse Not e.Data.GetDataPresent(FormatKey, False) OrElse
            (e.AllowedEffect And DragDropEffects.Move) = DragDropEffects.None Then Return False
        Return Guid.TryParse(TryCast(e.Data.GetData(FormatKey, False), String), id)
    End Function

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
