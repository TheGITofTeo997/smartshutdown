Imports System.Globalization

Friend Module L10n
    Friend Function T(italian As String, english As String) As String
        Return If(String.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "it", StringComparison.OrdinalIgnoreCase),
                  italian, english)
    End Function
End Module
