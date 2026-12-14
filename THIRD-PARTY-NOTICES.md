# Third-party notices

DNS Guardian is licensed under the GNU General Public License, version 3 only (the file LICENSE). That licence covers the code AppThrive.Ai LLC wrote. The components below were written by others and keep their own licences.

Each licence named here was read from the component's own package, on 2026-12-08, in the version this repository pins (Directory.Packages.props, global.json). The texts printed here, and the files named here, were copied from those packages on 2026-12-13. Nothing here was written from memory. Where a package gives its licence only as a web address, that is said, and the text behind the address was not read.

The .NET runtime is the one part whose exact version depends on where a build is made: a build can carry a later servicing version of .NET 11 than the one these texts were copied from. The version in use is named in the app, on Technical details, in the card Build.

Whether the GPL's terms need an additional permission for the Microsoft components that are distributed under Microsoft's own terms is an open question for a lawyer (docs/store-release.md, release checklist).

## Shipped inside the DNS Guardian package

Found by listing the files of the test packages of builds 0.1.1095.0 and 0.1.1179.0 (x64) and tracing each to the package it comes from. The licence texts that are too long to print here are files in the folder ThirdPartyLicenses of the installed package, and in the folder third-party-licenses of the source. Each is a copy of the file its package has, from the version named with the component; the three short texts printed below are there too.

### .NET runtime

What it is: the files that run the app (coreclr.dll, clrjit.dll, hostfxr.dll, the System and Microsoft.Extensions assemblies, and the other runtime files). The app is published self-contained.

Licence: MIT. Copyright (c) .NET Foundation and Contributors. The text is printed below.

The runtime includes code of others. Its own list of them is the file dotnet-runtime-THIRD-PARTY-NOTICES.txt.

Read from: the package Microsoft.NETCore.App.Runtime.win-x64 11.0.0 (its licence field, LICENSE.TXT and THIRD-PARTY-NOTICES.TXT).

### .NET native runtime

What it is: compiled into DnsGuardian.ElevatedHelper.exe, the helper that changes DNS settings, which is compiled ahead of time.

Licence: MIT, the same text and copyright as the .NET runtime.

Read from: the packages Microsoft.NETCore.App.Runtime.NativeAOT.win-x64 11.0.0 and runtime.win-x64.Microsoft.DotNet.ILCompiler 11.0.0 (each package's licence field; the first also has LICENSE.TXT and THIRD-PARTY-NOTICES.TXT).

### Windows App SDK 2.7.0

What it is: the window and its controls (Microsoft.WinUI.dll, the Microsoft.Windows projection files, the Microsoft.WindowsAppRuntime files, and the other files of its component packages Base, Foundation, InteractiveExperiences, WinUI, Runtime, DWrite, Widgets, Search, AI and ML).

Licence: "MICROSOFT SOFTWARE LICENSE TERMS, MICROSOFT WINDOWS APP SDK". These are Microsoft's own terms, not an open-source licence. The text is the file windows-app-sdk-license.txt.

Read from: the package Microsoft.WindowsAppSDK 2.7.0 and each component package (license.txt).

### Windows ML runtime 2.5.96

What it is: Microsoft.Windows.AI.MachineLearning.dll, Microsoft.ML.OnnxRuntime.dll, onnxruntime.dll and DirectML.dll. The Windows App SDK package brings it with it. DNS Guardian does not use it.

Licence: "MICROSOFT SOFTWARE LICENSE TERMS, Microsoft Windows ML Runtime". These are Microsoft's own terms. The text is the file windows-ml-runtime-license.txt. The open-source code inside it, among them ONNX and Eigen, is listed with each licence in the file windows-ml-runtime-ThirdPartyNotices.txt.

Read from: the package Microsoft.Windows.AI.MachineLearning 2.5.96 (license.txt, ThirdPartyNotices.txt).

### WebView2 loader and projection 1.0.3719.77

What it is: WebView2Loader.dll and the Microsoft.Web.WebView2.Core files. The Windows App SDK package brings them with it. DNS Guardian shows no web content.

Licence: a three-clause licence in Microsoft's name. Copyright (C) Microsoft Corporation. The text is printed below.

Read from: the package Microsoft.Web.WebView2 1.0.3719.77 (LICENSE.txt).

### Windows SDK projection for .NET

What it is: Microsoft.Windows.SDK.NET.dll and WinRT.Runtime.dll, which let .NET call Windows.

Licence: given by the package only as the address https://aka.ms/WinSDKLicenseURL. The text behind it was not read.

Read from: the package Microsoft.Windows.SDK.NET.Ref 10.0.26100.87 (its licence address).

### System.Numerics.Tensors 9.0.0

What it is: an assembly the Windows App SDK package brings with it.

Licence: MIT, the same text and copyright as the .NET runtime.

Read from: the package's licence field (MIT).

### Windows Community Toolkit, settings controls 8.3.261208

What it is: CommunityToolkit.WinUI.Controls.SettingsControls.dll, and what it brings with it: CommunityToolkit.WinUI.Triggers 8.3.261208, CommunityToolkit.WinUI.Helpers 8.3.261208, CommunityToolkit.WinUI.Extensions 8.3.261208 and CommunityToolkit.Common 8.2.1. They draw the cards of the pages.

Licence: MIT. Copyright © .NET Foundation and Contributors. The text is printed below.

Read from: each package's licence field and License.md.

### Windows App Runtime, beside the package

The test package also carries Microsoft.WindowsAppRuntime.2.msix beside the DNS Guardian package: the Windows App Runtime, which the install script installs when it is missing. It is Microsoft's, under the Windows App SDK terms named above.

## Licence texts

### The MIT License, as the .NET runtime's package gives it

The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

### The licence of the Windows Community Toolkit, as its package gives it

Windows Community Toolkit

Copyright © .NET Foundation and Contributors

All rights reserved.

MIT License (MIT)

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the “Software”), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED *AS IS*, WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NON-INFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

### The licence of WebView2, as its package gives it

Copyright (C) Microsoft Corporation. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

   * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
   * The name of Microsoft Corporation, or the names of its contributors 
may not be used to endorse or promote products derived from this
software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

## Used to build, not shipped

- Microsoft.Windows.CsWin32 0.3.371, which generates the declarations of Windows functions at build time: MIT (the package's licence field).
- Microsoft.Windows.SDK.Win32Metadata 71.0.45-preview, Microsoft.Windows.WDK.Win32Metadata 0.13.25-experimental and Microsoft.Windows.SDK.BuildTools.MSIX 1.7.251221100: each names a licence file sdk_license.txt in its package. The text was not read.
- Microsoft.Windows.SDK.BuildTools 10.0.28000.3231 and Microsoft.Windows.SDK.Win32Docs 0.1.42-alpha: given only as the address https://aka.ms/WinSDKLicenseURL. The text behind it was not read.
- Microsoft.DotNet.ILCompiler 11.0.0 and Microsoft.NET.ILLink.Tasks 11.0.0, the ahead-of-time compiler for the helper: MIT (each package's licence field).

## Used only by the tests, not shipped

- xunit.v3 4.0.4 and its parts (xunit.v3.assert, .common, .core.mtp-v2, .extensibility.core, .mtp-v2, .runner.common, .runner.inproc.console) and xunit.analyzers 2.4.0: Apache-2.0 (each package's licence field).
- Microsoft.Testing.Platform 2.5.3, Microsoft.Testing.Platform.MSBuild 2.5.3, Microsoft.Testing.Extensions.TrxReport 2.5.3 and its Abstractions, and Microsoft.Testing.Extensions.Telemetry 2.5.3: MIT (each package's licence field).
- Microsoft.Extensions.TimeProvider.Testing 11.0.1, Microsoft.ApplicationInsights 2.23.0, Microsoft.Bcl.AsyncInterfaces 6.0.0, Microsoft.Win32.Registry 5.0.0 and System.Security.AccessControl 6.0.1: MIT (each package's licence field).

## Not a component

Quad9 is a DNS service that DNS Guardian can set in Windows. No code or data of Quad9 is part of the package. DNS Guardian is not connected with Quad9.
