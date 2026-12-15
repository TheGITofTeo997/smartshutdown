Imports System.Linq
Imports System.Net.NetworkInformation
Imports System.Net.Sockets
Imports System.Threading
Imports System.Threading.Tasks

Friend Enum DevicePresence
    Unknown
    Online
    Offline
End Enum

Friend NotInheritable Class DevicePresenceTracker
    Private ReadOnly _pollGate As New SemaphoreSlim(1)
    Private ReadOnly _probe As Func(Of String, Integer, CancellationToken, Task(Of Boolean))
    Private ReadOnly _maxConcurrency As Integer
    Private _history As New Dictionary(Of Guid, SampleHistory)

    Public Sub New(Optional probe As Func(Of String, Integer, CancellationToken, Task(Of Boolean)) = Nothing,
                   Optional maxConcurrency As Integer = 4)
        ArgumentOutOfRangeException.ThrowIfLessThan(maxConcurrency, 1)
        _probe = probe
        If _probe Is Nothing Then _probe = AddressOf ProbeAsync
        _maxConcurrency = maxConcurrency
    End Sub

    Public Async Function PollAsync(devices As IEnumerable(Of DeviceDefinition),
                                    cancellationToken As CancellationToken) As Task(Of IReadOnlyDictionary(Of Guid, DevicePresence))
        ' Snapshot only connection addresses; never retain authentication data in the poller.
        Dim endpoints = devices.Select(Function(device) (Id:=device.Id,
                                                          IsLocal:=DeviceCatalog.IsLocal(device),
                                                          Host:=If(device.Host, "").Trim(),
                                                          Port:=device.Port)).ToArray()
        Await _pollGate.WaitAsync(cancellationToken).ConfigureAwait(False)
        Try
            Using slots As New SemaphoreSlim(_maxConcurrency)
                Dim pending = endpoints.Select(Function(endpoint) MeasureAsync(endpoint.IsLocal, endpoint.Host,
                                                                                endpoint.Port, slots,
                                                                                cancellationToken)).ToArray()
                Dim samples = Await Task.WhenAll(pending).ConfigureAwait(False)
                cancellationToken.ThrowIfCancellationRequested()
                Dim nextHistory As New Dictionary(Of Guid, SampleHistory)
                Dim result As New Dictionary(Of Guid, DevicePresence)
                For i = 0 To endpoints.Length - 1
                    Dim endpoint = endpoints(i)
                    Dim sample = samples(i)
                    Dim previous As SampleHistory = Nothing
                    If Not _history.TryGetValue(endpoint.Id, previous) OrElse previous.IsLocal <> endpoint.IsLocal OrElse
                        Not String.Equals(previous.Host, endpoint.Host, StringComparison.OrdinalIgnoreCase) OrElse
                        previous.Port <> endpoint.Port Then
                        previous = New SampleHistory(endpoint.IsLocal, endpoint.Host, endpoint.Port, DevicePresence.Unknown, 0)
                    End If

                    Dim state = DevicePresence.Unknown
                    Dim failures = 0
                    If sample.HasValue AndAlso sample.Value Then
                        state = DevicePresence.Online
                    ElseIf sample.HasValue Then
                        failures = Math.Min(2, previous.Failures + 1)
                        state = If(failures = 2, DevicePresence.Offline, previous.State)
                    End If
                    nextHistory(endpoint.Id) = New SampleHistory(endpoint.IsLocal, endpoint.Host, endpoint.Port, state, failures)
                    result(endpoint.Id) = state
                Next
                _history = nextHistory
                Return result
            End Using
        Finally
            _pollGate.Release()
        End Try
    End Function

    Private Async Function MeasureAsync(isLocal As Boolean, host As String, port As Integer, slots As SemaphoreSlim,
                                        token As CancellationToken) As Task(Of Boolean?)
        If isLocal Then Return True
        If host.Length = 0 OrElse port < 1 OrElse port > 65535 Then Return Nothing

        Await slots.WaitAsync(token).ConfigureAwait(False)
        Try
            Return Await _probe(host, port, token).ConfigureAwait(False)
        Finally
            slots.Release()
        End Try
    End Function

    Private Shared Async Function ProbeAsync(host As String, port As Integer, token As CancellationToken) As Task(Of Boolean)
        Using pingDeadline = CancellationTokenSource.CreateLinkedTokenSource(token)
            pingDeadline.CancelAfter(TimeSpan.FromMilliseconds(1200))
            Dim responded = Await PingAsync(host, pingDeadline.Token).ConfigureAwait(False)
            token.ThrowIfCancellationRequested()
            If responded Then Return True
        End Using
        Using connectDeadline = CancellationTokenSource.CreateLinkedTokenSource(token)
            connectDeadline.CancelAfter(TimeSpan.FromMilliseconds(1000))
            Dim responded = Await ConnectAsync(host, port, connectDeadline.Token).ConfigureAwait(False)
            token.ThrowIfCancellationRequested()
            Return responded
        End Using
    End Function

    Private Shared Async Function PingAsync(host As String, token As CancellationToken) As Task(Of Boolean)
        Using ping As New Ping()
            Try
                Dim reply = Await ping.SendPingAsync(host, TimeSpan.FromMilliseconds(1200),
                                                     cancellationToken:=token).ConfigureAwait(False)
                Return reply.Status = IPStatus.Success
            Catch ex As Exception When TypeOf ex Is PingException OrElse TypeOf ex Is ArgumentException OrElse
                                       TypeOf ex Is OperationCanceledException
                Return False
            End Try
        End Using
    End Function

    Private Shared Async Function ConnectAsync(host As String, port As Integer, token As CancellationToken) As Task(Of Boolean)
        Using client As New TcpClient()
            Try
                Await client.ConnectAsync(host, port, token).ConfigureAwait(False)
                Return True
            Catch ex As Exception When TypeOf ex Is SocketException OrElse TypeOf ex Is ArgumentException OrElse
                                       TypeOf ex Is OperationCanceledException
                Return False
            End Try
        End Using
    End Function

    Private NotInheritable Class SampleHistory
        Public Sub New(isLocal As Boolean, host As String, port As Integer, state As DevicePresence, failures As Integer)
            Me.IsLocal = isLocal
            Me.Host = host
            Me.Port = port
            Me.State = state
            Me.Failures = failures
        End Sub
        Public ReadOnly IsLocal As Boolean
        Public ReadOnly Host As String
        Public ReadOnly Port As Integer
        Public ReadOnly State As DevicePresence
        Public ReadOnly Failures As Integer
    End Class
End Class
