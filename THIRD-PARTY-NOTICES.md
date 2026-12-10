# Third-party notices

DNS Guardian is licensed under the GNU General Public License, version 3 only (`LICENSE`).
That licence covers the code AppThrive.Ai LLC wrote. The components below were written by
others and keep their own licences.

Each licence named here was read from the component's own package, on 2026-12-08, in the
version this repository pins (`Directory.Packages.props`, `global.json`). The second
column says where. Nothing here was written from memory. The full text of each licence is
in the named file of the package. Where a package gives its licence only as a web address,
that is said, and the text behind the address was not read.

Whether the GPL's terms need an additional permission for the Microsoft components that
are distributed under Microsoft's own terms is an open question for a lawyer
(`docs/store-release.md`, release checklist).

## Shipped inside the DNS Guardian package

Found by listing the files of the test package of build 0.1.1095.0 (x64) and tracing each
to the package it comes from.

| Component | Licence, as its package states it | Where it was read |
|---|---|---|
| .NET runtime 11.0.0 (`coreclr.dll`, `clrjit.dll`, `hostfxr.dll`, the `System.*` and `Microsoft.Extensions.*` assemblies, and the other runtime files); the app is published self-contained | MIT. "The MIT License (MIT). Copyright (c) .NET Foundation and Contributors". The package has its own `THIRD-PARTY-NOTICES.TXT` for the code the runtime itself includes. | `Microsoft.NETCore.App.Runtime.win-x64` 11.0.0: the package's licence field (`MIT`), `LICENSE.TXT`, `THIRD-PARTY-NOTICES.TXT` |
| .NET native runtime, compiled into `DnsGuardian.ElevatedHelper.exe` (the helper is compiled ahead of time) | MIT | `Microsoft.NETCore.App.Runtime.NativeAOT.win-x64` 11.0.0 and `runtime.win-x64.Microsoft.DotNet.ILCompiler` 11.0.0: each package's licence field (`MIT`); the first also has `LICENSE.TXT` and `THIRD-PARTY-NOTICES.TXT` |
| Windows App SDK 2.7.0 (`Microsoft.WinUI.dll`, the `Microsoft.Windows.*.Projection.dll` and `Microsoft.WindowsAppRuntime.*` files, and the other files of its component packages `Base`, `Foundation`, `InteractiveExperiences`, `WinUI`, `Runtime`, `DWrite`, `Widgets`, `Search`, `AI`, `ML`) | "MICROSOFT SOFTWARE LICENSE TERMS, MICROSOFT WINDOWS APP SDK": Microsoft's own terms, not an open-source licence | `Microsoft.WindowsAppSDK` 2.7.0 and each component package: `license.txt` |
| Windows ML runtime 2.5.96 (`Microsoft.Windows.AI.MachineLearning.dll`, `Microsoft.ML.OnnxRuntime.dll`, `onnxruntime.dll`, `DirectML.dll`), which the Windows App SDK package brings with it; DNS Guardian does not use it | "MICROSOFT SOFTWARE LICENSE TERMS, Microsoft Windows ML Runtime": Microsoft's own terms. The package's `ThirdPartyNotices.txt` lists the open-source code inside it, among them ONNX and Eigen, each with its licence. | `Microsoft.Windows.AI.MachineLearning` 2.5.96: `license.txt`, `ThirdPartyNotices.txt` |
| WebView2 loader and projection 1.0.3719.77 (`WebView2Loader.dll`, `Microsoft.Web.WebView2.Core.dll`, `.winmd`, `.Projection.dll`), which the Windows App SDK package brings with it; DNS Guardian shows no web content | A three-clause licence in Microsoft's name: "Copyright (C) Microsoft Corporation. All rights reserved. Redistribution and use in source and binary forms, with or without modification, are permitted provided that the following conditions are met ..." | `Microsoft.Web.WebView2` 1.0.3719.77: `LICENSE.txt` |
| Windows SDK projection for .NET (`Microsoft.Windows.SDK.NET.dll`, `WinRT.Runtime.dll`) | Given by the package only as the address `https://aka.ms/WinSDKLicenseURL`. The text behind it was not read. | `Microsoft.Windows.SDK.NET.Ref` 10.0.26100.87: the package's licence address |
| `System.Numerics.Tensors` 9.0.0, which the Windows App SDK package brings with it | MIT | The package's licence field (`MIT`) |
| Windows Community Toolkit, settings controls 8.3.261208 (`CommunityToolkit.WinUI.Controls.SettingsControls.dll`), and what it brings with it: `CommunityToolkit.WinUI.Triggers` 8.3.261208, `CommunityToolkit.WinUI.Helpers` 8.3.261208, `CommunityToolkit.WinUI.Extensions` 8.3.261208 and `CommunityToolkit.Common` 8.2.1. They draw the cards of the pages. Added on 2026-12-09 and read then. | MIT. "Copyright © .NET Foundation and Contributors" | Each package's licence field (`MIT`) and `License.md` |

The test package also carries `Microsoft.WindowsAppRuntime.2.msix` beside the DNS Guardian
package: the Windows App Runtime, which the install script installs when it is missing. It
is Microsoft's, under the Windows App SDK terms named above.

## Used to build, not shipped

| Component | Licence, as its package states it | Where it was read |
|---|---|---|
| `Microsoft.Windows.CsWin32` 0.3.371 (generates the declarations of Windows functions at build time) | MIT | The package's licence field (`MIT`) |
| `Microsoft.Windows.SDK.Win32Metadata` 71.0.45-preview, `Microsoft.Windows.WDK.Win32Metadata` 0.13.25-experimental, `Microsoft.Windows.SDK.BuildTools.MSIX` 1.7.251221100 | Each names a licence file `sdk_license.txt` in its package. The text was not read. | Each package's licence field |
| `Microsoft.Windows.SDK.BuildTools` 10.0.28000.3231, `Microsoft.Windows.SDK.Win32Docs` 0.1.42-alpha | Given only as the address `https://aka.ms/WinSDKLicenseURL`. The text behind it was not read. | Each package's licence address |
| `Microsoft.DotNet.ILCompiler` 11.0.0, `Microsoft.NET.ILLink.Tasks` 11.0.0 (the ahead-of-time compiler for the helper) | MIT | Each package's licence field (`MIT`) |

## A drawing, not a component

The mark of the state `DNS via VPN` (the files `StateViaVpn*` in the app's Assets folder
and in `artwork`) is the "Virtual Network" icon of Microsoft's Fluent UI System Icons,
filled variant. Licence: MIT, "Copyright (c) 2020 Microsoft Corporation", read on
2026-12-10 from the file `LICENSE` of `github.com/microsoft/fluentui-system-icons`. The
icon is not copied as a file: `build/New-StateIcons.ps1` draws it from its measures.

## Used only by the tests, not shipped

| Component | Licence, as its package states it | Where it was read |
|---|---|---|
| `xunit.v3` 4.0.4 and its parts (`xunit.v3.assert`, `.common`, `.core.mtp-v2`, `.extensibility.core`, `.mtp-v2`, `.runner.common`, `.runner.inproc.console`), `xunit.analyzers` 2.4.0 | Apache-2.0 | Each package's licence field (`Apache-2.0`) |
| `Microsoft.Testing.Platform` 2.5.3, `Microsoft.Testing.Platform.MSBuild` 2.5.3, `Microsoft.Testing.Extensions.TrxReport` 2.5.3 and `.Abstractions`, `Microsoft.Testing.Extensions.Telemetry` 2.5.3 | MIT | Each package's licence field (`MIT`) |
| `Microsoft.Extensions.TimeProvider.Testing` 11.0.1, `Microsoft.ApplicationInsights` 2.23.0, `Microsoft.Bcl.AsyncInterfaces` 6.0.0, `Microsoft.Win32.Registry` 5.0.0, `System.Security.AccessControl` 6.0.1 | MIT | Each package's licence field (`MIT`) |

## Not a component

Quad9 is a DNS service that DNS Guardian can set in Windows. No code or data of Quad9 is
part of the package. DNS Guardian is not connected with Quad9.
