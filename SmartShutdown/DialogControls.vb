Imports System.ComponentModel
Imports System.Drawing
Imports System.Drawing.Drawing2D
Imports System.Windows.Forms

''' <summary>Native text editing, with the same baseline and border in either theme.</summary>
Friend NotInheritable Class DialogInputFrame
    Inherits Panel

    Private ReadOnly _edit As TextBox

    Public Sub New(edit As TextBox)
        _edit = edit
        edit.Margin = New Padding(0)
        edit.BorderStyle = BorderStyle.None
        Margin = New Padding(0)
        Size = New Size(100, 34)
        TabStop = False
        SetStyle(ControlStyles.UserPaint Or ControlStyles.OptimizedDoubleBuffer Or ControlStyles.ResizeRedraw, True)
        Controls.Add(edit)
        AddHandler edit.GotFocus, Sub() Invalidate()
        AddHandler edit.LostFocus, Sub() Invalidate()
        AddHandler edit.BackColorChanged, Sub() Invalidate()
        AddHandler Click, Sub() edit.Focus()
    End Sub

    Protected Overrides Sub OnLayout(e As LayoutEventArgs)
        MyBase.OnLayout(e)
        Dim inset = LogicalToDeviceUnits(9)
        _edit?.SetBounds(inset, Math.Max(1, (ClientSize.Height - _edit.PreferredHeight) \ 2),
                         Math.Max(0, ClientSize.Width - inset * 2), _edit.PreferredHeight)
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        Dim light = _edit.BackColor.GetBrightness() >= 0.6F
        Using bg As New SolidBrush(_edit.BackColor), line As New Pen(If(SystemInformation.HighContrast,
              If(_edit.Focused, SystemColors.Highlight, SystemColors.WindowText),
              If(_edit.Focused, If(light, Color.FromArgb(0, 111, 92), Color.FromArgb(106, 230, 190)),
                 If(light, Color.FromArgb(158, 190, 181), Color.FromArgb(72, 101, 112)))))
            e.Graphics.FillRectangle(bg, ClientRectangle)
            If Width > 1 AndAlso Height > 1 Then e.Graphics.DrawRectangle(line, 0, 0, Width - 1, Height - 1)
        End Using
    End Sub
End Class

''' <summary>A themed picker with the usual button keyboard and menu behavior.</summary>
Friend NotInheritable Class DialogProfilePicker
    Inherits Button

    Private _selected As Integer = -1
    Private ReadOnly _menu As New ContextMenuStrip With {.ShowImageMargin = False, .ShowCheckMargin = True}
    Friend ReadOnly Property Items As New List(Of DeviceProfile)
    Friend Event SelectedIndexChanged As EventHandler

    Public Sub New()
        FlatStyle = FlatStyle.Flat
        UseVisualStyleBackColor = False
        Cursor = Cursors.Hand
        Height = 34
        TextAlign = ContentAlignment.MiddleLeft
        Padding = New Padding(8, 0, 18, 0)
    End Sub

    <DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Friend Property SelectedIndex As Integer
        Get
            Return _selected
        End Get
        Set(value As Integer)
            If value = _selected Then Return
            If value < -1 OrElse value >= Items.Count Then Throw New ArgumentOutOfRangeException(NameOf(value))
            _selected = value
            Text = If(SelectedItem?.ToString(), "")
            RaiseEvent SelectedIndexChanged(Me, EventArgs.Empty)
        End Set
    End Property

    <DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)>
    Friend Property SelectedItem As DeviceProfile
        Get
            Return If(_selected < 0, Nothing, Items(_selected))
        End Get
        Set(value As DeviceProfile)
            SelectedIndex = Items.IndexOf(value)
        End Set
    End Property

    Protected Overrides Function IsInputKey(keyData As Keys) As Boolean
        Select Case keyData And Keys.KeyCode
            Case Keys.Up, Keys.Down, Keys.Home, Keys.End, Keys.F4
                Return True
        End Select
        Return MyBase.IsInputKey(keyData)
    End Function

    Protected Overrides Sub OnKeyDown(e As KeyEventArgs)
        MyBase.OnKeyDown(e)
        If e.KeyCode = Keys.F4 OrElse (e.Alt AndAlso e.KeyCode = Keys.Down) Then
            OnClick(EventArgs.Empty)
        ElseIf e.KeyCode = Keys.Down OrElse e.KeyCode = Keys.Up Then
            If Items.Count > 0 Then SelectedIndex = Math.Clamp(_selected + If(e.KeyCode = Keys.Down, 1, -1), 0, Items.Count - 1)
        ElseIf e.KeyCode = Keys.Home OrElse e.KeyCode = Keys.End Then
            If Items.Count > 0 Then SelectedIndex = If(e.KeyCode = Keys.Home, 0, Items.Count - 1)
        Else
            Return
        End If
        e.Handled = True
        e.SuppressKeyPress = True
    End Sub

    Protected Overrides Sub OnClick(e As EventArgs)
        MyBase.OnClick(e)
        While _menu.Items.Count > 0
            Dim old = _menu.Items(0)
            _menu.Items.RemoveAt(0)
            old.Dispose()
        End While
        _menu.BackColor = BackColor
        _menu.ForeColor = ForeColor
        _menu.Renderer = If(SystemInformation.HighContrast, New ToolStripSystemRenderer(),
                            DirectCast(New ToolStripProfessionalRenderer(New PickerColors(BackColor, FlatAppearance.MouseOverBackColor, FlatAppearance.BorderColor)), ToolStripRenderer))
        For i = 0 To Items.Count - 1
            Dim index = i
            Dim optionItem As New ToolStripMenuItem(Items(i).ToString()) With {.Checked = i = _selected,
                .ForeColor = ForeColor, .BackColor = BackColor, .Padding = New Padding(4, 3, 5, 3)}
            AddHandler optionItem.Click, Sub() SelectedIndex = index
            _menu.Items.Add(optionItem)
        Next
        _menu.MinimumSize = New Size(Width, 0)
        _menu.Show(Me, New Point(0, Height))
    End Sub

    Protected Overrides Sub OnPaint(e As PaintEventArgs)
        MyBase.OnPaint(e)
        Dim x = ClientSize.Width - LogicalToDeviceUnits(14)
        Dim y = ClientSize.Height \ 2
        Dim d = LogicalToDeviceUnits(4)
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias
        Using ink As New Pen(ForeColor, 1.4F) With {.StartCap = LineCap.Round, .EndCap = LineCap.Round, .LineJoin = LineJoin.Round}
            e.Graphics.DrawLines(ink, {New Point(x - d, y - 2), New Point(x, y + 2), New Point(x + d, y - 2)})
        End Using
    End Sub

    Protected Overrides Sub Dispose(disposing As Boolean)
        If disposing Then _menu.Dispose()
        MyBase.Dispose(disposing)
    End Sub

    Private NotInheritable Class PickerColors
        Inherits ProfessionalColorTable

        Private ReadOnly _surface, _active, _line As Color
        Public Sub New(surface As Color, active As Color, line As Color)
            _surface = surface
            _active = active
            _line = line
            UseSystemColors = False
        End Sub
        Public Overrides ReadOnly Property ToolStripDropDownBackground As Color
            Get
                Return _surface
            End Get
        End Property
        Public Overrides ReadOnly Property ImageMarginGradientBegin As Color
            Get
                Return _surface
            End Get
        End Property
        Public Overrides ReadOnly Property ImageMarginGradientMiddle As Color
            Get
                Return _surface
            End Get
        End Property
        Public Overrides ReadOnly Property ImageMarginGradientEnd As Color
            Get
                Return _surface
            End Get
        End Property
        Public Overrides ReadOnly Property MenuItemSelected As Color
            Get
                Return _active
            End Get
        End Property
        Public Overrides ReadOnly Property MenuBorder As Color
            Get
                Return _line
            End Get
        End Property
        Public Overrides ReadOnly Property MenuItemBorder As Color
            Get
                Return _line
            End Get
        End Property
    End Class
End Class
