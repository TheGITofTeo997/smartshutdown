Imports System.Drawing
Imports System.Linq
Imports System.Threading
Imports System.Windows.Forms

Partial Friend NotInheritable Class SSMainForm
    Private ReadOnly _monitor As DevicePresenceTracker
    Private ReadOnly _presenceTimer As New System.Windows.Forms.Timer With {.Interval = 15000}
    Private ReadOnly _pulseTimer As New System.Windows.Forms.Timer With {.Interval = 90}
    Private ReadOnly _presenceToken As New CancellationTokenSource()
    Private _polling As Boolean
    Private _monitorDisposed As Boolean
    Private _presenceSnapshot As New Dictionary(Of Guid, (Host As String, Port As Integer, Status As DevicePresence))()

    Private Sub BeginPresenceTracking()
        AddHandler Shown,
            Sub()
                _presenceTimer.Start()
                _pulseTimer.Start()
                PollPresence()
            End Sub
        AddHandler _presenceTimer.Tick, Sub() PollPresence()
        AddHandler _pulseTimer.Tick, Sub() PulseVisibleCards()
        AddHandler Disposed,
            Sub()
                If _monitorDisposed Then Return
                _monitorDisposed = True
                _presenceTimer.Dispose()
                _pulseTimer.Dispose()
                _presenceToken.Cancel()
                _presenceToken.Dispose()
            End Sub
    End Sub

    Private Async Sub PollPresence()
        If _polling OrElse _running IsNot Nothing OrElse _loadFailed OrElse IsDisposed Then Return
        _polling = True
        Dim snapshot = _settings.Devices.Select(Function(d) d.Copy()).ToList()
        Try
            Dim results = Await _monitor.PollAsync(snapshot, _presenceToken.Token)
            If IsDisposed OrElse _running IsNot Nothing Then Return
            Dim current As New Dictionary(Of Guid, (Host As String, Port As Integer, Status As DevicePresence))()
            For Each device In snapshot
                Dim status As DevicePresence = DevicePresence.Unknown
                If results.TryGetValue(device.Id, status) Then current(device.Id) = (device.Host, device.Port, status)
            Next
            _presenceSnapshot = current
            SyncPresence()
        Catch ex As OperationCanceledException
            ' Closing the app cancels probes.
        Catch ex As Exception
            ' Leave the last view in place and retry on the next timer tick.
        Finally
            _polling = False
        End Try
    End Sub

    Private Function PresenceFor(device As DeviceDefinition) As DevicePresence
        If IsLocal(device) Then Return DevicePresence.Online
        Dim row As (Host As String, Port As Integer, Status As DevicePresence) = ("", 0, DevicePresence.Unknown)
        If _presenceSnapshot.TryGetValue(device.Id, row) AndAlso
            row.Port = device.Port AndAlso String.Equals(row.Host, device.Host, StringComparison.OrdinalIgnoreCase) Then Return row.Status
        Return DevicePresence.Unknown
    End Function

    Private Sub SyncPresence()
        Dim removed = _settings.Devices.Where(Function(d) Not IsLocal(d) AndAlso _selection.Contains(d.Id) AndAlso
                                                            PresenceFor(d) <> DevicePresence.Online).ToList()
        If removed.Count > 0 Then
            For Each device In removed
                _selection.Remove(device.Id)
            Next
            Dim localRemoved = False
            For Each device In _settings.Devices.Where(Function(d) IsLocal(d))
                localRemoved = _selection.Remove(device.Id) OrElse localRemoved
            Next
            AppendLog(String.Join(", ", removed.Select(Function(d) d.DisplayName)) & L10n.T(": non raggiungibile, deselezionato.", ": unreachable and deselected.") &
                      If(localRemoved, L10n.T(" Anche This PC è stato deselezionato per sicurezza.", " This PC was also deselected for safety."), ""), LogLevel.Warning)
        End If
        Dim byId = _settings.Devices.ToDictionary(Function(d) d.Id)
        For Each card In _cards.Controls.OfType(Of GlassCard)()
            If Not TypeOf card.Tag Is Guid Then Continue For
            Dim device As DeviceDefinition = Nothing
            If Not byId.TryGetValue(DirectCast(card.Tag, Guid), device) Then Continue For
            Dim status = PresenceFor(device)
            card.SetPresence(status)
            Dim check = card.Controls.OfType(Of CheckBox)().FirstOrDefault()
            If check Is Nothing Then Continue For
            check.Enabled = status = DevicePresence.Online
            check.Checked = _selection.Contains(device.Id)
        Next
        UpdateButtons()
    End Sub

    Private Sub PulseVisibleCards()
        If IsDisposed OrElse Not Visible OrElse WindowState = FormWindowState.Minimized OrElse SystemInformation.HighContrast Then Return
        Dim phase = (Environment.TickCount64 Mod 1800) / 1800.0
        Dim intensity = CSng((1.0 - Math.Cos(phase * Math.PI * 2.0)) / 2.0)
        Dim viewport = _cards.ClientRectangle
        For Each card In _cards.Controls.OfType(Of GlassCard)()
            If card.Visible AndAlso viewport.IntersectsWith(card.Bounds) Then card.PulsePresence(intensity)
        Next
    End Sub
End Class
