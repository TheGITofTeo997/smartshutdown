Imports System.Net.NetworkInformation
Imports System.Net.Sockets
Imports System.Threading
Imports System.Threading.Tasks

Friend Enum LogLevel
    Information
    Success
    Warning
    [Error]
End Enum

Friend Module SSUtil
    Public Function NormalizeFingerprint(value As String) As String
        If String.IsNullOrWhiteSpace(value) Then Return String.Empty

        Dim normalized = value.Trim()
        If normalized.StartsWith("SHA256:", StringComparison.OrdinalIgnoreCase) Then
            normalized = normalized.Substring("SHA256:".Length)
        End If
        Return normalized.TrimEnd("="c)
    End Function

    Public Async Function ClientIsAliveAsync(host As String, port As Integer,
                                             cancellationToken As CancellationToken) As Task(Of Boolean)
        Dim pingResponded = Await Task.Run(Function()
                                               cancellationToken.ThrowIfCancellationRequested()
                                               Using ping As New Ping()
                                                   Try
                                                       Return ping.Send(host, 1200).Status = IPStatus.Success
                                                   Catch ex As PingException
                                                       Return False
                                                   End Try
                                               End Using
                                           End Function, cancellationToken)
        If pingResponded Then Return True

        cancellationToken.ThrowIfCancellationRequested()
        Using client As New TcpClient()
            Try
                Await client.ConnectAsync(host, port).WaitAsync(TimeSpan.FromSeconds(1), cancellationToken)
                Return True
            Catch ex As TimeoutException
                Return False
            Catch ex As SocketException
                Return False
            Catch ex As OperationCanceledException
                If cancellationToken.IsCancellationRequested Then Throw
                Return False
            End Try
        End Using
    End Function

End Module
