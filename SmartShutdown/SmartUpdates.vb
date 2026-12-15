Imports System.Globalization
Imports System.IO
Imports System.Net.Http
Imports System.Security.Cryptography
Imports System.Text.Json
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks

Friend NotInheritable Class SmartUpdate
    Friend ReadOnly Property Version As Version
    Friend ReadOnly Property FileName As String
    Friend ReadOnly Property Size As Long
    Friend ReadOnly Property ReleasePage As Uri
    Friend ReadOnly Property AssetUrl As Uri
    Friend ReadOnly Property Digest As String
    Friend Sub New(version As Version, fileName As String, size As Long, releasePage As Uri, assetUrl As Uri, digest As String)
        Me.Version = version
        Me.FileName = fileName
        Me.Size = size
        Me.ReleasePage = releasePage
        Me.AssetUrl = assetUrl
        Me.Digest = digest
    End Sub
End Class

Friend Module SmartUpdates
    Private Const Repo As String = "TheGITofTeo997/smartshutdown"
    Private Const MaxSize As Long = 134217728
    Private Const ApiLimit As Integer = 1048576
    Private ReadOnly Client As New HttpClient(New HttpClientHandler With {.AllowAutoRedirect = False})

    Friend Async Function CheckAsync(current As Version, Optional token As CancellationToken = Nothing) As Task(Of SmartUpdate)
        Using limit = CancellationTokenSource.CreateLinkedTokenSource(token)
            limit.CancelAfter(TimeSpan.FromSeconds(15))
            Using request As New HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/" & Repo & "/releases/latest")
                request.Headers.UserAgent.ParseAdd("SmartShutdown")
                request.Headers.Accept.ParseAdd("application/vnd.github+json")
                Using result = Await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(False)
                    If result.StatusCode = Net.HttpStatusCode.NotFound Then Return Nothing
                    result.EnsureSuccessStatusCode()
                    Using input = Await result.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(False),
                          memory As New MemoryStream()
                        Dim buffer(8191) As Byte
                        While True
                            Dim count = Await input.ReadAsync(buffer.AsMemory(), limit.Token).ConfigureAwait(False)
                            If count = 0 Then Exit While
                            If memory.Length + count > ApiLimit Then Throw New InvalidDataException("Release metadata is too large.")
                            memory.Write(buffer, 0, count)
                        End While
                        Using doc = JsonDocument.Parse(memory.ToArray())
                            Return ParseRelease(doc.RootElement, current)
                        End Using
                    End Using
                End Using
            End Using
        End Using
    End Function

    Friend Function ParseRelease(release As JsonElement, current As Version) As SmartUpdate
        If release.GetProperty("draft").GetBoolean() OrElse release.GetProperty("prerelease").GetBoolean() Then Return Nothing
        Dim tag = release.GetProperty("tag_name").GetString()
        If tag Is Nothing OrElse Not Regex.IsMatch(tag, "\Av(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z", RegexOptions.CultureInvariant) Then Return Nothing
        Dim available As Version = Nothing
        If Not Version.TryParse(tag.Substring(1), available) Then Return Nothing
        Dim installed As New Version(current.Major, current.Minor, Math.Max(0, current.Build))
        If available <= installed Then Return Nothing

        Dim filename = "SmartShutdown-" & tag.Substring(1) & ".exe"
        Dim url = "https://github.com/" & Repo & "/releases/download/" & tag & "/" & filename
        Dim page As New Uri("https://github.com/" & Repo & "/releases/tag/" & tag)
        Dim answer As SmartUpdate = Nothing
        For Each asset In release.GetProperty("assets").EnumerateArray()
            If asset.GetProperty("name").GetString() <> filename Then Continue For
            If answer IsNot Nothing Then Throw New InvalidDataException("Duplicate release asset.")
            Dim digestNode As JsonElement
            If Not asset.TryGetProperty("digest", digestNode) OrElse digestNode.ValueKind <> JsonValueKind.String Then
                Throw New InvalidDataException("Release asset has no digest.")
            End If
            Dim digest = digestNode.GetString()
            Dim size = asset.GetProperty("size").GetInt64()
            If asset.GetProperty("state").GetString() <> "uploaded" OrElse size <= 0 OrElse size > MaxSize OrElse
                Not String.Equals(asset.GetProperty("browser_download_url").GetString(), url, StringComparison.Ordinal) OrElse
                Not Regex.IsMatch(digest, "\Asha256:[0-9a-fA-F]{64}\z", RegexOptions.CultureInvariant) Then
                Throw New InvalidDataException("Invalid release asset metadata.")
            End If
            answer = New SmartUpdate(available, filename, size, page, New Uri(url), digest.Substring(7))
        Next
        Return answer
    End Function

    Private Function IsCdn(uri As Uri) As Boolean
        Return uri.IsAbsoluteUri AndAlso uri.Scheme = Uri.UriSchemeHttps AndAlso uri.IsDefaultPort AndAlso
            uri.UserInfo.Length = 0 AndAlso uri.Fragment.Length = 0 AndAlso
            (uri.Host = "release-assets.githubusercontent.com" OrElse uri.Host = "objects.githubusercontent.com")
    End Function

    Friend Async Function DownloadAsync(update As SmartUpdate, destination As String, Optional token As CancellationToken = Nothing) As Task
        Dim fullPath = Path.GetFullPath(destination)
        Dim temporary = Path.Combine(Path.GetDirectoryName(fullPath), ".SmartShutdown-" & Guid.NewGuid().ToString("N") & ".part")
        Dim url = "https://github.com/" & Repo & "/releases/download/v" & update.Version.ToString(3) & "/" & update.FileName
        If update.AssetUrl.AbsoluteUri <> url OrElse update.FileName <> "SmartShutdown-" & update.Version.ToString(3) & ".exe" OrElse
            update.Size <= 0 OrElse update.Size > MaxSize OrElse Not Regex.IsMatch(update.Digest, "\A[0-9a-fA-F]{64}\z") Then
            Throw New InvalidDataException("Invalid update metadata.")
        End If
        If File.Exists(fullPath) Then Throw New IOException("Destination already exists.")
        Dim ownsTemp = False
        Try
            Using limit = CancellationTokenSource.CreateLinkedTokenSource(token)
                limit.CancelAfter(TimeSpan.FromMinutes(5))
                Dim address = update.AssetUrl
                For redirects = 0 To 3
                    Using request As New HttpRequestMessage(HttpMethod.Get, address)
                        request.Headers.UserAgent.ParseAdd("SmartShutdown")
                        Using result = Await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(False)
                            If {301, 302, 303, 307, 308}.Contains(CInt(result.StatusCode)) Then
                                Dim nextAddress = result.Headers.Location
                                If nextAddress Is Nothing OrElse Not IsCdn(nextAddress) OrElse redirects = 3 Then Throw New InvalidDataException("Untrusted release redirect.")
                                address = nextAddress
                                Continue For
                            End If
                            result.EnsureSuccessStatusCode()
                            If result.Content.Headers.ContentLength.HasValue AndAlso result.Content.Headers.ContentLength.Value <> update.Size Then
                                Throw New InvalidDataException("Unexpected release asset size.")
                            End If
                            Using input = Await result.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(False),
                                  output As New FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, True),
                                  hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256)
                                ownsTemp = True
                                Await CopyVerifiedAsync(input, output, hash, update, limit.Token).ConfigureAwait(False)
                            End Using
                            limit.Token.ThrowIfCancellationRequested()
                            ' Preserve Windows' Internet-zone warning before finalizing the downloaded EXE.
                            Dim zone = "[ZoneTransfer]" & vbCrLf & "ZoneId=3" & vbCrLf & "HostUrl=" & update.AssetUrl.AbsoluteUri & vbCrLf
                            Await File.WriteAllTextAsync(temporary & ":Zone.Identifier", zone, Text.Encoding.ASCII, limit.Token).ConfigureAwait(False)
                            limit.Token.ThrowIfCancellationRequested()
                            File.Move(temporary, fullPath, False)
                            ownsTemp = False
                            Return
                        End Using
                    End Using
                Next
            End Using
        Finally
            If ownsTemp Then File.Delete(temporary)
        End Try
    End Function

    Friend Async Function CopyVerifiedAsync(input As Stream, output As Stream, hash As IncrementalHash, update As SmartUpdate, token As CancellationToken) As Task
        Dim buffer(65535) As Byte
        Dim total As Long = 0
        While True
            Dim length = Await input.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(False)
            If length = 0 Then Exit While
            total += length
            If total > update.Size Then Throw New InvalidDataException("Release asset is larger than advertised.")
            hash.AppendData(buffer, 0, length)
            Await output.WriteAsync(buffer.AsMemory(0, length), token).ConfigureAwait(False)
        End While
        If total <> update.Size OrElse Not String.Equals(Convert.ToHexString(hash.GetHashAndReset()), update.Digest, StringComparison.OrdinalIgnoreCase) Then
            Throw New InvalidDataException("Release asset SHA-256 or size does not match GitHub metadata.")
        End If
        Await output.FlushAsync(token).ConfigureAwait(False)
    End Function
End Module