# Records docs/images/demo.gif, the README's demo, from the Gallery sample.
#
#   dotnet build -c Release samples/ConsoleForge.Gallery
#   vhs docs/demo.tape
#
# Needs VHS (https://github.com/charmbracelet/vhs) with ttyd and ffmpeg on PATH. Re-record
# after a release that changes how the Gallery looks.

Output docs/images/demo.gif

Set Shell "bash"
Set FontSize 16
Set Width 1200
Set Height 720
Set Padding 12
Set Framerate 24
Set TypingSpeed 60ms
Set Theme "Builtin Dark"

Hide
Type "clear && dotnet samples/ConsoleForge.Gallery/bin/Release/net10.0/ConsoleForge.Gallery.dll"
Enter
Sleep 2.5s
Show

Sleep 1.2s
# Walk the sidebar: each page is a pure View of the same model.
Down@450ms 5
Sleep 2.5s
Down@450ms 2
Sleep 1.5s
Down
Sleep 2s

# Themes switch at runtime with one message.
Type "t"
Sleep 1.3s
Type "t"
Sleep 1.3s
Type "t"
Sleep 1.3s

# The command palette is built from the app's KeyMap.
Ctrl+P
Sleep 900ms
Type "theme"
Sleep 1.2s
Enter
Sleep 1.5s

# A modal over the page, focus moved into the content first.
Down@450ms 5
Sleep 800ms
Enter
Sleep 600ms
Enter
Sleep 2s
Type "y"
Sleep 1.8s

Hide
Escape
Type "q"
