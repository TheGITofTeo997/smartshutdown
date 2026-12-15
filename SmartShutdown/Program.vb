Imports System.IO
Imports System.Windows.Forms

Friend Module Program
    <STAThread>
    Public Function Main(args As String()) As Integer
        Dim helperResult = PortableUpdate.RunHelper(args)
        If helperResult.HasValue Then Return helperResult.Value
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2)
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)
        If args.Length = 2 AndAlso args(0) = "--self-test" Then
            Try
                SelfTest.Run()
                File.WriteAllText(args(1), "PASS: profiles, DPAPI, Windows fail-safe, cancellation, per-device lifecycle, WinForms layout, updater metadata and integrity")
                Return 0
            Catch ex As Exception
                File.WriteAllText(args(1), ex.ToString())
                Return 1
            End Try
        End If
        Using form As New SSMainForm(checkForUpdates:=Not PortableUpdate.IsUpdateRestart(args))
            PortableUpdate.RegisterStarted(form, args)
            Application.Run(form)
        End Using
        Return 0
    End Function
End Module
