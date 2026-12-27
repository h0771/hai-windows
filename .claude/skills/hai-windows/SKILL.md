---
name: hai-windows
description: Install, update, change or fix Hai for Windows, the offline Iraqi Arabic voice control for a PC. Use when asked to install Hai on a computer, add a voice command (أمر صوتي) or an app name to it, or when it does not hear or act. يستعمل لتثبيت Hai على الحاسبة وإضافة أوامر صوتية إله.
---

# Hai for Windows

One source file, `Hai.cs`, compiled by the C# 5 compiler inside Windows (no `$""`, `?.`, `=>` members or `out var`). `install.ps1` downloads whisper.cpp and its model with pinned checksums, builds, runs the self-test and puts Hai on the desktop. No administrator rights.

- Install or update: `irm https://raw.githubusercontent.com/h0771/hai-windows/main/install.ps1 | iex` in PowerShell, or `powershell -ExecutionPolicy Bypass -File install.ps1` in a clone. It closes a running Hai first.
- Check without acting: `./Hai.exe --test`, `./Hai.exe --wav file.wav` (16 kHz mono; prints the text, the command, and `[wake]` for the wake words), `./Hai.exe --apps` (names it can open). Run these from Git Bash: PowerShell does not wait for or show their output.
- Problems are in `error.log`. Never log what the user said.

## Add a command

1. Add its phrases to `orders` in `Words`. An app that people call by an Arabic name goes in `known`.
2. Add its action to `Pc.Do`.
3. Add the phrase, and similar sentences that must not match, to `Words.Test`. Add it to the help text in `Face` and to `README.md`.

## Rules that stay

- The microphone waits for "هاي هاي" only after the user said yes (`wake.txt`), and never while the computer is locked.
- Nothing that deletes, sends, pays or turns the computer off. Words that sound like a command but mean one of those go in `never`.
- Typed text stays on one line, because a line break can send a message or run a command.
- Never close the desktop or taskbar window: that opens the shutdown question.
- The speech server listens on 127.0.0.1 only, and nothing the user says leaves the computer.
