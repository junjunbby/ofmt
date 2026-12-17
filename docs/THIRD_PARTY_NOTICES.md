# Third-Party Notices – OFMT (Onyx Fortnite Modding Tool)

OFMT uses the following third-party components. The license texts are stored under `docs/licenses/` and are included with distributions of the application where required.

| Component | Version | License | Use |
|---|---|---|---|
| Magick.NET | 15.1.2 | Apache-2.0 | Texture inspection, alpha check, PNG export |
| ImageMagick (native, via Magick.NET) | bundled with Magick.NET | ImageMagick License | Native image processing |
| Microsoft.Data.Sqlite | 10.0.1 | MIT | SQLite catalog access |
| SQLitePCLRaw (core, provider and lib.e_sqlite3) | 2.1.14 | Apache-2.0 | SQLite interop and native bundle |
| SQLite (native) | bundled with SQLitePCLRaw | Public Domain | Local asset catalog database |
| AssimpNetter | 6.0.6 | MIT | Managed FBX/GLB/glTF importer |
| Assimp (native, via AssimpNetter) | 6.0.6 | BSD-3-Clause | Native asset import |
| Three.js | 0.170.0 | MIT | Local WebGL viewport |
| Three.js FBXLoader / NURBS addons | r170 | MIT | Local FBX preview, same Three.js renderer |
| fflate | 0.8.2 | MIT | FBXLoader decompression dependency |
| Microsoft Edge WebView2 | Evergreen runtime | Microsoft proprietary terms | Embedded browser host |
| Windows App SDK / WinUI 3 | 2.0.1 | MIT | Windows desktop UI |
| xUnit | 2.9.3 | Apache-2.0 | Tests only, not shipped |
| Microsoft.NET.Test.Sdk | 17.14.1 | MIT | Tests only, not shipped |
| Blender | 5.2.0 LTS (external) | GPL (external program) | FBX export/verification; not redistributed |
| UAssetAPI | 1.1.1 (source in `UAssetAPI/`) | MIT | Reading/writing `.uasset`/`.uexp` weapon assets; embedded repak binding |
| repak (via UAssetAPI binding) | embedded in UAssetAPI | MIT | Building and reading classic `.pak` containers |
| repak CLI | 0.2.3 (bundled as `EmbeddedTools/repak.exe.gz`, embedded resource) | MIT OR Apache-2.0 | Classic `.pak` verification/building; extracted automatically into the `Tools` folder with license texts |
| retoc / retoc-cli | 0.1.5 (bundled as `EmbeddedTools/retoc.exe.gz`, embedded resource) | MIT | IoStore (`to-zen`) packing and Legacy ↔ Zen conversion; extracted automatically into the `Tools` folder with license text |
| vgmstream-cli (optional, external) | not bundled | see upstream (ISC-style) | Optional decode of WEM/ADPCM/FSB/BIKA/XMA/AT9 to WAV; auto-detected only |
| UnrealPak / Unreal Editor Python | UE 4.26 (external, not bundled) | Epic Games EULA | Auto-detected; not redistributed |
| oo2core_9_win64.dll (Oodle) | external, not bundled | RAD Game Tools / Epic | Auto-detected in game/UE installs or via setup hint (OodleUE); never redistributed |
| FModel `.fbkp` format research | format reference only | GPL-3.0 (FModel) | Only the documented backup format is parsed; no FModel code copied |
| CUE4Parse / UnrealLocres / JsonAsAsset / UAssetEditor | ideas/reference only, not bundled | MIT / respective licenses | Locres format and JSON-driven physics workflow inspired by open research notes; no source files copied |
| Ultimate Fortnite Modding Tool (UFMT) | legacy upstream source under `UFMT/` (not part of the OFMT build) | MIT | Reference for the Unreal cook command-line invocation; legacy source tree kept for reference only, not linked into OFMT |

## Magick.NET

Copyright Dirk Lemstra and contributors. Licensed under the Apache License, Version 2.0.

Full text: `docs/licenses/Magick.NET-Apache-2.0.txt`  
Project: https://github.com/dlemstra/Magick.NET

## ImageMagick

Copyright © 1999 ImageMagick Studio LLC, a non-profit organization dedicated to making software imaging solutions freely available.

The native Magick.NET package includes ImageMagick. The ImageMagick License requires attribution and inclusion of the license when ImageMagick is redistributed.

Full text: `docs/licenses/ImageMagick.txt`  
Project: https://imagemagick.org/

## Microsoft.Data.Sqlite

Copyright (c) Microsoft Corporation. All rights reserved.

Licensed under the MIT License. The package provides the ADO.NET provider used by the local asset catalog.

Full text: `docs/licenses/Microsoft.Data.Sqlite-MIT.txt`  
Project: https://learn.microsoft.com/dotnet/standard/data/sqlite/

## SQLitePCLRaw

Copyright (c) Eric Sink and contributors.

Licensed under the Apache License, Version 2.0. The `SQLitePCLRaw.lib.e_sqlite3` package ships the native SQLite build used by Microsoft.Data.Sqlite.

Full text: `docs/licenses/SQLitePCLRaw-Apache-2.0.txt`  
Project: https://github.com/ericsink/SQLitePCL.raw

## SQLite

SQLite is in the public domain. The authors disclaim copyright and dedicate the source code to the public domain. The native library is bundled through SQLitePCLRaw and is used only for the local asset catalog.

Notice: `docs/licenses/SQLite-PUBLIC-DOMAIN.txt`  
Project: https://www.sqlite.org/copyright.html

## AssimpNetter

Copyright (c) AssimpNetter contributors. Based on AssimpNet, Copyright (c) 2012–2018 Nicholas Woodfield.

Licensed under the MIT License. AssimpNetter is a maintained fork of AssimpNet and adds glTF 2.0 support through the current Assimp native library. The package also contains the Assimp native license text.

Full text: `docs/licenses/AssimpNetter-LICENSE.txt`  
Project: https://github.com/Saalvage/AssimpNetter

## Assimp

Copyright (c) 2006–2026, assimp team. All rights reserved.

Licensed under the BSD 3-Clause License. The native `assimp.dll` is shipped by the AssimpNetter NuGet package.

Full text: `docs/licenses/assimp-BSD-3-Clause.txt`  
Project: https://github.com/assimp/assimp

## Three.js

Copyright © 2010–2026 three.js authors.

Licensed under the MIT License. The vendored files are in `src/Ofmt.App/Viewport/vendor/`.

Full text: `docs/licenses/three.js-MIT.txt`  
Project: https://threejs.org/

The vendored `FBXLoader.js`, `NURBSCurve.js` and `NURBSUtils.js` are part of the Three.js distribution and use the same MIT license.

## fflate

Copyright (c) 2020 Arjun Barrett and contributors.

Licensed under the MIT License. The vendored `addons/libs/fflate.module.js` is a dependency of the local FBXLoader.

Full text: `docs/licenses/fflate-MIT.txt`  
Project: https://github.com/101arrowz/fflate

## Microsoft Edge WebView2

The application uses the Microsoft Edge WebView2 Runtime through the `Microsoft.Web.WebView2` package. WebView2 is proprietary Microsoft software and is not redistributed by this repository. The Evergreen runtime is installed on the user's machine or installed by the application's installer in a later phase.

Notice: `docs/licenses/WebView2-NOTICE.txt`  
License terms: https://developer.microsoft.com/microsoft-edge/api/eula/webview2  
Product information: https://learn.microsoft.com/microsoft-edge/webview2/

## Windows App SDK / WinUI 3

Copyright (c) Microsoft Corporation.

Licensed under the MIT License. The application uses the Windows App SDK NuGet package for WinUI 3.

Full text: `docs/licenses/WindowsAppSDK-MIT.txt`  
Project: https://github.com/microsoft/WindowsAppSDK

## Blender

Blender is an external program. It is not bundled or redistributed by OFMT. The application invokes a user-installed `blender.exe` to export and verify FBX files.

Blender is free software under the GNU General Public License. The exact version and license are available in the Blender installation and at https://www.blender.org/about/license/.

## UAssetAPI and repak

UAssetAPI is included as source under `UAssetAPI/` and is referenced by `Ofmt.Weapons`. It is licensed under the MIT License; the license text is in `UAssetAPI/LICENSE`. UAssetAPI embeds `repak_bind` from the repak project (MIT License, Copyright 2024 Truman Kilen and contributors).

`repak` 0.2.3 and `retoc` 0.1.5 command-line tools for Windows x64 are bundled with OFMT as gzip-compressed embedded resources (`src/Ofmt.Weapons/EmbeddedTools/`). On Windows they are extracted automatically on first use into `Tools` next to the executable (fallback: `%LOCALAPPDATA%\OFMT\Tools`) with SHA-256 verification, and their license texts (`repak-LICENSE-MIT.txt`, `repak-LICENSE-APACHE.txt`, `retoc-LICENSE-MIT.txt`) are extracted next to them. Copies live in `docs/licenses/`. A manually configured path, environment variable or PATH entry still wins. On non-Windows platforms the Windows executables are not executed; the manual fallback applies.

`UnrealPak`, Blender, Unreal Editor Python, `vgmstream-cli` and `oo2core_9_win64.dll` are not bundled. OFMT auto-detects them in standard install folders or reports a clear setup hint and download link.

## Ultimate Fortnite Modding Tool (UFMT) – legacy source and reference

OFMT's Unreal cooking follows the cook command-line invocation used by the Ultimate Fortnite Modding Tool (UFMT): `UnrealEditor-Cmd.exe "<uproject>" -run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow -Silent`.

UFMT: https://github.com/zyron999/Ultimate-Fortnite-Modding-Tool  
License: MIT License, Copyright (c) 2026 notzyron. The MIT license text is in the repository root `LICENSE`.

The legacy UFMT source tree is kept unchanged under `UFMT/` (with its separate `UFMT.sln`) as an upstream reference. It is not referenced by `OFMT.slnx`, is not compiled into any `Ofmt.*` assembly and is not part of the OFMT application binaries or test suite. `src/Ofmt.Weapons/Services/UnrealCookService.cs` is an independent implementation written for OFMT; UFMT was consulted as a reference for the command-line arguments and workflow. Any third-party dependencies of the legacy `UFMT/` tree are outside the OFMT build and are not shipped by OFMT.

## Test-only packages

The test project uses xUnit (Apache-2.0), xunit.runner.visualstudio (Apache-2.0) and Microsoft.NET.Test.Sdk (MIT). These packages are not part of the shipped application. Their license files are available in the NuGet packages under the user's package cache.

## Notes

- This notice is not legal advice. The project must review the final distribution, especially WebView2, ImageMagick and Blender, before shipping.
- No Fortnite assets, Epic assets, FnGameProj files or extracted game content are included in this repository.
- Test models and textures under `assets/test` were generated by `tools/Ofmt.TestAssetGenerator` from original geometry and colors.
