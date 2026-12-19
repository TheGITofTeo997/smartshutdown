Imports System.Linq

Friend NotInheritable Class DeviceProfile
    Public Sub New(id As String, label As String, ParamArray commands As String())
        Me.Id = id
        Me.Label = label
        Me.Commands = Array.AsReadOnly(commands)
    End Sub
    Public ReadOnly Property Id As String
    Public ReadOnly Property Label As String
    Public ReadOnly Property Commands As IReadOnlyList(Of String)
    Public Overrides Function ToString() As String
        Return Label
    End Function
End Class

Friend Module DeviceCatalog
    Friend Const Debian As String = "debian"
    Friend Const Opnsense As String = "opnsense"
    Friend Const Asustor As String = "asustor-adm"
    ' Keep the normal OS shutdown path; never force power-off or retry an uncertain request.
    Friend Const AdmPowerOff As String = "uid=$(id -u) || exit 1; if [ ""$uid"" = 0 ]; then exec /sbin/poweroff; else exec sudo -n /sbin/poweroff; fi"
    Friend Const OpnsensePowerOff As String = "/usr/local/etc/rc.halt"
    ' Keep the native hooks, but allow sshd to report the detached launch before they run.
    ' A failed launch is never retried as an immediate halt.
    Friend Const OpnsenseScheduledPowerOff As String =
        "/bin/sh -c 'test ""$(/usr/bin/id -u)"" = 0 && test -x " & OpnsensePowerOff &
        " && exec /usr/sbin/daemon -f /bin/sh -c ""/bin/sleep 5 && exec " & OpnsensePowerOff & """'"
    Friend Const Windows As String = "windows-local"

    Friend ReadOnly Profiles As IReadOnlyList(Of DeviceProfile) = Array.AsReadOnly({
        New DeviceProfile(Debian, "Debian · SSH", "poweroff"),
        New DeviceProfile(Opnsense, "OPNsense · SSH", "8", OpnsenseScheduledPowerOff),
        New DeviceProfile(Asustor, "ASUSTOR ADM · SSH", AdmPowerOff),
        New DeviceProfile(Windows, L10n.T("Windows · Questo PC", "Windows · This PC"))
    })

    Friend Function FindProfile(profileId As String) As DeviceProfile
        Return Profiles.FirstOrDefault(Function(p) p.Id = profileId)
    End Function

    Friend Function IsLocal(device As DeviceDefinition) As Boolean
        Return device.ProfileId = Windows
    End Function
End Module

Friend NotInheritable Class DeviceDefinition
    Public Property Id As Guid = Guid.NewGuid()
    Public Property DisplayName As String = ""
    Public Property ProfileId As String = ""
    Public Property Host As String = ""
    Public Property Port As Integer = 22
    Public Property UserName As String = ""
    Public Property IconPng As Byte()
    Public Property CredentialBlob As Byte()
    Public Property PasswordBlob As Byte()
    Public Property ShutdownGroup As Integer
    Public Property HostKeyFingerprint As String = ""

    Public Function Copy() As DeviceDefinition
        Return DirectCast(MemberwiseClone(), DeviceDefinition)
    End Function
End Class
