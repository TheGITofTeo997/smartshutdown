Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json
Imports System.Threading

Friend Module SmartUpdateTests
    Friend Sub Run()
        Dim data = Encoding.UTF8.GetBytes("only bytes, not a program")
        Dim digest = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant()
        Const releaseUrl As String = "https://github.com/TheGITofTeo997/smartshutdown/releases/download/v4.0.0/"
        Dim response = JsonSerializer.Serialize(New With {.draft = False, .prerelease = False, .tag_name = "v4.0.0",
            .assets = {New With {.name = "SmartShutdown-4.0.0-win-x64-portable.zip", .browser_download_url = releaseUrl & "SmartShutdown-4.0.0-win-x64-portable.zip",
                       .digest = "sha256:" & digest, .size = 55555, .state = "uploaded"},
                       New With {.name = "SmartShutdown-4.0.0.exe", .browser_download_url = releaseUrl & "SmartShutdown-4.0.0.exe",
                       .digest = "sha256:" & digest, .size = data.Length, .state = "uploaded"}}})
        Using payload = JsonDocument.Parse(response)
            Dim update = SmartUpdates.ParseRelease(payload.RootElement, New Version(3, 0, 0, 123))
            Check(update IsNot Nothing AndAlso update.FileName = "SmartShutdown-4.0.0.exe" AndAlso update.Digest = digest, "select exact EXE")
            Check(SmartUpdates.ParseRelease(payload.RootElement, New Version(4, 0, 0, 123)) Is Nothing, "ignore current")
            Check(SmartUpdates.ParseRelease(payload.RootElement, New Version(5, 0, 0)) Is Nothing, "no downgrade")
            Using input As New MemoryStream(data), output As New MemoryStream(), hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256)
                SmartUpdates.CopyVerifiedAsync(input, output, hash, update, CancellationToken.None).GetAwaiter().GetResult()
                Check(data.SequenceEqual(output.ToArray()), "verified content")
            End Using
            For Each tampered In {data.Select(Function(b) CByte(b Xor 128)).ToArray(), data.Take(data.Length - 1).ToArray(),
                                  data.Concat({CByte(0)}).ToArray()}
                Using input As New MemoryStream(tampered), output As New MemoryStream(), hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256)
                    ExpectInvalid(Sub() SmartUpdates.CopyVerifiedAsync(input, output, hash, update, CancellationToken.None).GetAwaiter().GetResult())
                End Using
            Next
        End Using
        Using unsigned = JsonDocument.Parse(response.Replace("sha256:" & digest, ""))
            ExpectInvalid(Sub() SmartUpdates.ParseRelease(unsigned.RootElement, New Version(3, 0, 0)))
        End Using
        Using external = JsonDocument.Parse(response.Replace("https://github.com/", "https://example.test/"))
            ExpectInvalid(Sub() SmartUpdates.ParseRelease(external.RootElement, New Version(3, 0, 0)))
        End Using
        Using prerelease = JsonDocument.Parse(response.Replace("v4.0.0", "v4.0.0-rc.1"))
            Check(SmartUpdates.ParseRelease(prerelease.RootElement, New Version(3, 0, 0)) Is Nothing, "ignore prerelease")
        End Using
    End Sub

    Private Sub Check(value As Boolean, label As String)
        If Not value Then Throw New InvalidOperationException("Updater self-test failed: " & label)
    End Sub

    Private Sub ExpectInvalid(action As Action)
        Try
            action()
        Catch ex As InvalidDataException
            Return
        End Try
        Throw New InvalidOperationException("Updater self-test failed: incomplete, invalid or untrusted update accepted.")
    End Sub
End Module