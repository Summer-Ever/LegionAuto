Option Explicit
' Hidden launcher: run the given command line with no visible console window.
Dim sh, cmd, i, a, rc
Set sh = CreateObject("WScript.Shell")
cmd = ""
For i = 0 To WScript.Arguments.Count - 1
  a = WScript.Arguments(i)
  If InStr(a, " ") > 0 Then a = """" & a & """"
  If cmd <> "" Then cmd = cmd & " "
  cmd = cmd & a
Next
If cmd = "" Then WScript.Quit 2
rc = sh.Run(cmd, 0, True)
WScript.Quit rc
