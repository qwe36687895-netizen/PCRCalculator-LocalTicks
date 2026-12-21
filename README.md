# LocalTicks 2 for PCRCalculator

Unofficial Windows x64 server update for personal noncommercial use. Based on [cc004/PCRCalculator at a626800d](https://github.com/cc004/PCRCalculator/tree/a626800d2b038879621e987f128d2859c44124cf). This version includes upstream changes through PRs 37, 38 and 39. The desktop client uses the unmodified upstream code.

## Corresponding source

All LocalTicks changes are here in editable source form. The unified diff in localticks.patch contains every in-place edit to the pinned server and shared code. The server directory contains the new C# files, project and runtime configuration. The rest is obtained from the [exact upstream archive](https://codeload.github.com/cc004/PCRCalculator/zip/a626800d2b038879621e987f128d2859c44124cf) by build.py. No private saves, test inputs, game resource bundles or runtime binaries are included in this repository.

## Building

Use Windows x64, Python 3.10 or later, Git for Windows, the .NET 8 SDK (tested with 8.0.302), .NET Framework 4.x and ASP.NET Core Runtime 8 for the blue executable. NuGet packages and versions are listed in server/PCRCalculatorServer.csproj. From a fresh checkout run the following command.

    python build.py

An optional first argument can point to the downloaded upstream zip. Source materializes in base and engine. To rebuild after editing engine run python build.py --build-only. Build output is written under bin. The build also runs scheduler and directional damage reduction tests. This server patch must be applied only to its own source tree. For Unity desktop builds use the untouched upstream project and its BuildScript with Unity 6000.0.58f2.

## Installation and operation

Back up the existing MZQ directory before installation. Use the official Windows x64 2.11.1 distribution for game-independent runtime files. Keep the user's own legitimately obtained assets, models and settings local. Stop any local server or optimizer before updating. Never replace player saves or the save directory.

* Keep the unmodified 2.11.1 release server as server/PCRCalculatorServer.original.exe.
* Install the three bin subdirectory executables under server. Use the names PCRCalculatorServer.exe for standard, PCRCalculatorServer.blue.exe for blue and PCRCalculatorServer.upstream.exe for upstream.
* Put bin/Switch.exe and the launchers in server/LocalTicks. The selector verifies the standard build and original release hashes before switching.
* Launch with --server --host 127.0.0.1 --port 18080 for standard, or use 18081 for blue. The standard endpoint retains upstream sampled damage. The blue variant computes the independent expectation in OnceResult.exceptDamage for ordinary guild battles.
* MZQ_TICKS=0 disables deferred timing. MZQ_TICK_WORKERS limits parallel workers. PCRCALC_AB_MEMORY=0 restores full resource loading. Set these before launch when needed.

The standard server forwards nonstandard or mixed /simulate batches to a local unmodified upstream build. If it is absent, the retained original release is used when available. The child exits after 90 idle seconds. The original release can also be selected explicitly for rollback.

See LICENSE and NOTICE.md before use or redistribution.
