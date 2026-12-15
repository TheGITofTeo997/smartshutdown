Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Drawing.Imaging
Imports System.Reflection
Imports System.Windows.Forms

Friend NotInheritable Class BrandPanel
    Inherits Panel

    Friend Shared ReadOnly Mark As Image = LoadMark("SmartShutdown.Brand.png")
    Friend Shared ReadOnly BannerMark As Image = LoadMark("SmartShutdown.BrandSolid.png")
    Private _light As Boolean
    Friend Sub SetLight(value As Boolean)
        _light = value
        Invalidate(True)
    End Sub

    Public Sub New()
        SetStyle(ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
    End Sub

    Private Shared Function LoadMark(name As String) As Image
        Using resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            If resource Is Nothing Then Throw New InvalidOperationException("SmartShutdown logo resource missing.")
            Using source = Image.FromStream(resource)
                Return New Bitmap(source, New Size(256, 256))
            End Using
        End Using
    End Function

    Protected Overrides Sub OnPaintBackground(e As PaintEventArgs)
        If ClientSize.Width <= 0 OrElse ClientSize.Height <= 0 Then Return
        Using gradient As New LinearGradientBrush(ClientRectangle, If(_light, Color.FromArgb(239, 251, 246), Color.FromArgb(18, 45, 50)), If(_light, Color.FromArgb(178, 225, 214), Color.FromArgb(21, 78, 64)), 0.0F)
            e.Graphics.FillRectangle(gradient, ClientRectangle)
        End Using
        Dim diameter = ClientSize.Height * 4
        Dim markBounds As New Rectangle(ClientSize.Width - diameter + ClientSize.Height, -diameter \ 3, diameter, diameter)
        Using attributes As New ImageAttributes()
            Dim matrix As New ColorMatrix With {.Matrix33 = If(_light, 0.13F, 0.085F)}
            attributes.SetColorMatrix(matrix)
            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic
            e.Graphics.DrawImage(Mark, markBounds, 0, 0, Mark.Width, Mark.Height, GraphicsUnit.Pixel, attributes)
        End Using
    End Sub
End Class
