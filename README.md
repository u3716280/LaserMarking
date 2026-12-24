# LaserMarking

Native Windows workstation for a DAJA S4 Pro whose installed BslAppSimple reports
`SIMPLEDBK2JP_A`, version `5.18.6`. WPF targets **.NET Framework 4.8, x86**.
No Python, BslAppSimple executable, or vendor DLL is included.

## What the first build does

- Draw rectangle, ellipse, line and vector outlines of installed-font text. `{serial}` resolves to a padded counter. Preview, save and reopen `.lmjob` projects.
- Discover and read a BSL DBK2JP board through its existing Cypress driver; load the machine's own `Plug/markcfg0`; preview the outline with the red pilot; send fiber vector paths, and request a software stop.
- Keep machine config out of Git. The app checks coordinates and calibration file size before it sends a job. A Mark action asks for confirmation. The serial advances only when the driver reports that the job queue drained.
- Text uses the installed Segoe UI font and is converted to vector outlines. QR, filled text, raster engraving and DXF are outside this first build.
- Inspect a BslAppSimple 5.2.4 `.orzx` file in read-only mode and make a verified byte-identical copy. A sample-derived test path imports one two-point line, or exports one line using the user's own blank and line BSL files as templates. This is **not** general `.orzx` support.

**Hardware verification is outstanding.** The driver upstream has been tested on a
DBK2JP family board, not this exact `SIMPLEDBK2JP_A` + laser source. Its queue
completion bit is not verified for this machine. If it cannot confirm completion,
the app reports an error and leaves the serial unchanged. Text is **outline
only**; hatch, filled engraving, image raster, rotary and `.cor` optical
correction are not yet implemented. Do not use this build for production marks
without testing the machine's wiring, field calibration, laser source, framing,
and output behavior on scrap material.

The driver warns that laser outputs can stay latched if the host is killed or
USB is disconnected while they are live. The application's Stop button is a
software request. Keep the machine's physical emergency stop and interlocks
operational. Do not treat USB fault polling as a physical interlock.

## Build on Windows

Install Visual Studio 2022 with **.NET desktop development** and the .NET
Framework 4.8 targeting pack; install Rust stable. The Cypress CYUSB3 driver
that came with the machine must already work with BslAppSimple.

```powershell
./scripts/fetch-driver.ps1
cargo test --manifest-path bridge/Cargo.toml
cargo build --release --manifest-path bridge/Cargo.toml
msbuild LaserMarking.sln /p:Configuration=Release /p:Platform=x86
copy bridge\target\release\laserbridge.exe src\LaserMarking\bin\Release\
```

Run `src\LaserMarking\bin\Release\LaserMarking.exe`. GitHub Actions also
builds a `LaserMarking-Windows.zip` artifact on each push. It has no vendor
runtime bundled and is unsigned. The development environment in which this
repository was authored is Linux; it did not have Windows or the DAJA machine,
so the Windows binary and physical mark still require verification.

Select the **exact `Plug/markcfg0` from this machine**, not `LmcPar.cfg`.
The supplied sample ZIP contained `FIELDSIZE=100` in `Plug/markcfg0` while a
different `LmcPar.cfg` field was 70; the machine's current calibration takes
precedence. Do not replace its config with another user's values. The app
reads this file; it never changes it.

## Architecture

```
LaserMarking.exe (WPF / .NET Framework 4.8 / x86)
    ├─ job model + text-to-vector planner + preview
    └─ laserbridge.exe (native Rust process)
         └─ CtrlBSL DBK2JP USB transport → existing CYUSB3 driver → board
```

The build script fetches
[`gamerpaddy/CtrlBSL`](https://github.com/gamerpaddy/CtrlBSL)
at revision `2023b7293758abc6116db198c5cadc94e24dd11d` (WTFPL).
The Rust bridge uses its `rust/` package as a local build dependency.
Only its source is downloaded when building; the repo does not copy vendor
DLLs or distribute private machine settings. CtrlBSL documents the USB
transport and how its laser output behaves. Its own evidence covers one board;
compatibility with this board revision is an inference to test, not a claim.

The handoff from WPF to the bridge is a validated text plan held in a temporary
file. Only the bridge has USB access. `STOP` on its stdin asks it to halt at the
next path boundary. Neither the `.lmjob` file nor the temporary plan is a
firmware or G-code file.

## Validation before production

1. Verify `Detect board` and `Read status` with BslAppSimple closed. If the
   device is absent, inspect the CYUSB3 driver and USB ID in Device Manager.
2. Compare `Plug/markcfg0` with the machine's installed configuration and
   inspect field dimensions. Test the red outline while the laser source is
   isolated; check direction and position across the full field.
3. Verify physical E-stop/interlock independently of the PC. Test a small
   single line at a low, source-appropriate setting on scrap material, and
   verify software stop and loss-of-USB behavior.
4. Only then test text outlines and serial operation. Confirm the completed
   serial manually until job completion has been confirmed on this board.

## BSL project format testing

`Inspect BSL .orzx` reads the supplied BslAppSimple 5.2.4 binary variant
(header version 60), reports its object count and readable labels without
changing the editable job. `Copy BSL .orzx` writes to a new filename and
checks the copy's SHA-256 against the original bytes. `Import BSL line` loads
the two endpoints of a verified two-point sample into a new `.lmjob`; it does
not import its pen parameters. `Export BSL line` requires selecting the user's
**blank** and **single-line** `.orzx` files from the same BslAppSimple 5.2.4
installation. It builds a new file containing one line in a 100 mm field. It
never overwrites either template or an existing output file.

The blank and line samples have identical document bytes except the object
count and document UUID; the line sample adds a 266-byte record containing two
float32 XY vertices. This test writer reuses the template's opaque settings
and line record, changing only the count and four coordinates. Pen parameters
are inherited from the line template, **not** the LaserMarking job. The user
opened a generated test file in BslAppSimple and confirmed that it displayed
a centered horizontal 20 mm line. This verifies that one generated file opens
and its line geometry displays as intended. Other positions, line lengths,
pen settings, and actual marking still need validation **before any marking**.
Text, multiple objects, serial data, fills and encrypted `.orzx`
remain unsupported. User samples and machine-specific data are excluded from
this public repository.

## Source evidence

The user-supplied archive contains a Windows PE32 x86 `BslAppSimple.exe`,
`SeaBase.dll`/`SeaMark.dll`, `Plug/markcfg0`, and localization entries for text,
serials, drawing and marking. The user-provided board screenshot shows
`SIMPLEDBK2JP_A` and version `5.18.6`. REA was used to inventory the desktop
application and imports; it does not provide the manufacturer's source code.
