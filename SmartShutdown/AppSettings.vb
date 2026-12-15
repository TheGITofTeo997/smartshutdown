Imports System.IO
Imports System.Linq
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.Json

Friend NotInheritable Class AppSettings
    Public Property Version As Integer = 2
    Public Property Devices As New List(Of DeviceDefinition)
    Public Property ThemeMode As String = "system"
End Class

Friend NotInheritable Class StoredSecrets
    Public Property PrivateKey As Byte()
    Public Property Passphrase As String = ""
End Class

Friend NotInheritable Class StoredPasswords
    Public Property SshPassword As String = ""
    Public Property SudoPassword As String = ""
End Class

Friend NotInheritable Class SettingsStore
    Private ReadOnly _path As String
    Private ReadOnly _gate As New Object()
    Private Shared ReadOnly JsonOptions As New JsonSerializerOptions With {.WriteIndented = True}

    Public Sub New(Optional settingsPath As String = Nothing)
        _path = If(settingsPath, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                             "SmartShutdown", "devices.v2.json"))
    End Sub

    Public Function Load() As AppSettings
        If Not File.Exists(_path) Then
            Return New AppSettings With {.Devices = New List(Of DeviceDefinition) From {
                New DeviceDefinition With {.DisplayName = L10n.T("Questo PC", "This PC"), .ProfileId = DeviceCatalog.Windows}
            }}
        End If
        Dim config = JsonSerializer.Deserialize(Of AppSettings)(File.ReadAllText(_path))
        If config Is Nothing OrElse config.Version <> 2 OrElse config.Devices Is Nothing OrElse
            config.Devices.Any(Function(d) d Is Nothing OrElse d.Id = Guid.Empty OrElse FindProfile(d.ProfileId) Is Nothing) OrElse
            config.Devices.Select(Function(d) d.Id).Distinct().Count() <> config.Devices.Count OrElse
            config.Devices.Where(Function(d) IsLocal(d)).Count() > 1 Then
            Throw New InvalidDataException(L10n.T("Elenco dispositivi di SmartShutdown danneggiato o non supportato.", "Unsupported or damaged SmartShutdown device list."))
        End If
        Return config
    End Function

    Public Sub Save(config As AppSettings)
        SyncLock _gate
            Dim folder = Path.GetDirectoryName(_path)
            Directory.CreateDirectory(folder)
            Dim stage = Path.Combine(folder, ".devices-" & Guid.NewGuid().ToString("N") & ".tmp")
            Try
                Dim json = JsonSerializer.SerializeToUtf8Bytes(config, JsonOptions)
                Using output As New FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None)
                    output.Write(json, 0, json.Length)
                    output.Flush(True)
                End Using
                File.Move(stage, _path, True)
            Finally
                If File.Exists(stage) Then File.Delete(stage)
            End Try
        End SyncLock
    End Sub

    Public Shared Function Protect(deviceId As Guid, secret As StoredSecrets) As Byte()
        Dim clear = JsonSerializer.SerializeToUtf8Bytes(secret)
        Try
            Return ProtectedData.Protect(clear, Entropy(deviceId), DataProtectionScope.CurrentUser)
        Finally
            CryptographicOperations.ZeroMemory(clear)
        End Try
    End Function

    Public Shared Function Unprotect(device As DeviceDefinition) As StoredSecrets
        If device.CredentialBlob Is Nothing OrElse device.CredentialBlob.Length = 0 Then
            Throw New InvalidOperationException(L10n.T("Non è stata salvata una chiave SSH per questo dispositivo.", "No SSH key has been saved for this host."))
        End If
        Dim clear = ProtectedData.Unprotect(device.CredentialBlob, Entropy(device.Id), DataProtectionScope.CurrentUser)
        Try
            Dim secret = JsonSerializer.Deserialize(Of StoredSecrets)(clear)
            If secret Is Nothing OrElse secret.PrivateKey Is Nothing OrElse secret.PrivateKey.Length = 0 Then
                Throw New InvalidDataException(L10n.T("La chiave SSH manca nelle credenziali salvate.", "Missing SSH key in credential record."))
            End If
            Return secret
        Finally
            CryptographicOperations.ZeroMemory(clear)
        End Try
    End Function

    Public Shared Function HasSshCredential(device As DeviceDefinition) As Boolean
        If device.CredentialBlob IsNot Nothing AndAlso device.CredentialBlob.Length > 0 Then Return True
        Try
            Dim secret = UnprotectPasswords(device)
            Dim available = secret.SshPassword.Length > 0
            secret.SshPassword = ""
            secret.SudoPassword = ""
            Return available
        Catch ex As Exception When TypeOf ex Is CryptographicException OrElse TypeOf ex Is JsonException OrElse TypeOf ex Is InvalidDataException
            Return False
        End Try
    End Function

    Public Shared Function ValidPassword(value As String) As Boolean
        Return value IsNot Nothing AndAlso value.Length <= 1024 AndAlso
            Not value.Any(Function(c) c = ChrW(0) OrElse c = ChrW(10) OrElse c = ChrW(13))
    End Function

    Public Shared Function ProtectPasswords(device As DeviceDefinition, secret As StoredPasswords) As Byte()
        If Not ValidPassword(secret.SshPassword) OrElse Not ValidPassword(secret.SudoPassword) Then
            Throw New InvalidDataException("Invalid password data.")
        End If
        If secret.SshPassword = "" AndAlso secret.SudoPassword = "" Then Return Nothing
        Dim clear = JsonSerializer.SerializeToUtf8Bytes(secret)
        Try
            Return ProtectedData.Protect(clear, PasswordEntropy(device), DataProtectionScope.CurrentUser)
        Finally
            CryptographicOperations.ZeroMemory(clear)
        End Try
    End Function

    Public Shared Function UnprotectPasswords(device As DeviceDefinition) As StoredPasswords
        If device.PasswordBlob Is Nothing Then Return New StoredPasswords()
        Dim clear = ProtectedData.Unprotect(device.PasswordBlob, PasswordEntropy(device), DataProtectionScope.CurrentUser)
        Try
            Dim secret = JsonSerializer.Deserialize(Of StoredPasswords)(clear)
            If secret Is Nothing OrElse Not ValidPassword(secret.SshPassword) OrElse Not ValidPassword(secret.SudoPassword) Then
                Throw New InvalidDataException("Invalid password record.")
            End If
            Return secret
        Finally
            CryptographicOperations.ZeroMemory(clear)
        End Try
    End Function

    Private Shared Function PasswordEntropy(device As DeviceDefinition) As Byte()
        Dim identity = {device.Id.ToString("N"), device.Host.ToUpperInvariant(),
                        device.Port.ToString(Globalization.CultureInfo.InvariantCulture), device.UserName}
        Return Encoding.UTF8.GetBytes("SmartShutdown/v2/password/" & JsonSerializer.Serialize(identity))
    End Function

    Private Shared Function Entropy(id As Guid) As Byte()
        Return Encoding.UTF8.GetBytes("SmartShutdown/v2/credential/" & id.ToString("N"))
    End Function
End Class
