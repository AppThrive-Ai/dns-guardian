# Third-party notices

DNS Guardian is licensed under the GNU General Public License, version 3 only. That license covers the code AppThrive.Ai LLC wrote. The components below were written by others and keep their own licenses.

## In this app

### .NET runtime

Runs the app, and is compiled into the helper that changes DNS settings. License: MIT. Copyright (c) .NET Foundation and Contributors.

[Package on nuget.org](https://www.nuget.org/packages/Microsoft.NETCore.App.Runtime.win-x64/11.0.0) · [License](https://licenses.nuget.org/MIT) · [Project](https://dot.net/) · [Source](https://github.com/dotnet/dotnet)

### Windows App SDK 2.7.0

The window and its controls. License: Microsoft's own terms, "MICROSOFT SOFTWARE LICENSE TERMS, MICROSOFT WINDOWS APP SDK"; not an open-source license.

[Package on nuget.org](https://www.nuget.org/packages/Microsoft.WindowsAppSDK/2.7.0) · [License terms](https://www.nuget.org/packages/Microsoft.WindowsAppSDK/2.7.0/License) · [Project](https://github.com/microsoft/windowsappsdk)

### Windows ML runtime 2.5.96

Comes with the Windows App SDK; DNS Guardian does not use it. License: Microsoft's own terms, "MICROSOFT SOFTWARE LICENSE TERMS, Microsoft Windows ML Runtime". It includes open-source code of others, among them ONNX and Eigen.

[Package on nuget.org](https://www.nuget.org/packages/Microsoft.Windows.AI.MachineLearning/2.5.96) · [License terms](https://www.nuget.org/packages/Microsoft.Windows.AI.MachineLearning/2.5.96/License) · [Project](https://github.com/microsoft/windowsml)

### WebView2 loader 1.0.3719.77

Comes with the Windows App SDK; DNS Guardian shows no web content. License: a three-clause license in Microsoft's name, printed below. Copyright (C) Microsoft Corporation.

[Package on nuget.org](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.3719.77) · [License](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.3719.77/License) · [Project](https://aka.ms/webview)

### Windows SDK projection for .NET

Lets .NET call Windows. Its package gives its license only as an address; the text behind it was not read for this list.

[Package on nuget.org](https://www.nuget.org/packages/Microsoft.Windows.SDK.NET.Ref/10.0.26100.87) · [The license address its package gives, which downloads a file](https://aka.ms/WinSDKLicenseURL)

### System.Numerics.Tensors 9.0.0

Comes with the Windows App SDK. License: MIT, with the same text and copyright as the .NET runtime.

[Package on nuget.org](https://www.nuget.org/packages/System.Numerics.Tensors/9.0.0) · [License](https://licenses.nuget.org/MIT) · [Project](https://dot.net/)

### Windows Community Toolkit 8.3.261208

Draws the cards of the pages. License: MIT. Copyright © .NET Foundation and Contributors.

[Package on nuget.org](https://www.nuget.org/packages/CommunityToolkit.WinUI.Controls.SettingsControls/8.3.261208) · [License](https://licenses.nuget.org/MIT) · [Project](https://github.com/CommunityToolkit/Windows)

## License texts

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

### The license of the Windows Community Toolkit, as its package gives it

Windows Community Toolkit

Copyright © .NET Foundation and Contributors

All rights reserved.

MIT License (MIT)

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the “Software”), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED *AS IS*, WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NON-INFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

### The license of WebView2, as its package gives it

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

## License files that ship with the app

A copy of each license file, as its package has it, is in the folder ThirdPartyLicenses of the installed app and in the folder third-party-licenses of the source.

- dotnet-runtime-LICENSE.txt: the MIT License printed above.
- dotnet-runtime-THIRD-PARTY-NOTICES.txt: the .NET runtime's own list of the code of others that it includes, each with its license.
- windows-app-sdk-license.txt: Microsoft's terms for the Windows App SDK.
- windows-ml-runtime-license.txt: Microsoft's terms for the Windows ML runtime.
- windows-ml-runtime-ThirdPartyNotices.txt: the Windows ML runtime's list of the open-source code inside it, each with its license.
- webview2-LICENSE.txt: the WebView2 license printed above.
- windows-community-toolkit-License.md: the Windows Community Toolkit's license printed above.

## Used to build or to test, not in the app

- Microsoft.Windows.CsWin32 0.3.371, which generates the declarations of Windows functions at build time: MIT.
- Microsoft.DotNet.ILCompiler 11.0.0 and Microsoft.NET.ILLink.Tasks 11.0.0, the ahead-of-time compiler for the helper: MIT.
- Microsoft.Windows.SDK.Win32Metadata 71.0.45-preview, Microsoft.Windows.WDK.Win32Metadata 0.13.25-experimental and Microsoft.Windows.SDK.BuildTools.MSIX 1.7.251221100: each names a license file sdk_license.txt in its package. The text was not read.
- Microsoft.Windows.SDK.BuildTools 10.0.28000.3231 and Microsoft.Windows.SDK.Win32Docs 0.1.42-alpha: license given only as the address aka.ms/WinSDKLicenseURL. The text behind it was not read.
- xunit.v3 4.0.4 with its parts, and xunit.analyzers 2.4.0, for the tests: Apache-2.0.
- Microsoft.Testing.Platform 2.5.3 with its MSBuild, TrxReport and Telemetry packages, for the tests: MIT.
- Microsoft.Extensions.TimeProvider.Testing 11.0.1, Microsoft.ApplicationInsights 2.23.0, Microsoft.Bcl.AsyncInterfaces 6.0.0, Microsoft.Win32.Registry 5.0.0 and System.Security.AccessControl 6.0.1, for the tests: MIT.

## How this list was made

The components were found by listing the files of the test packages of builds 0.1.1095.0 and 0.1.1179.0 (x64) and tracing each to the package it comes from. Each license was read from the component's own package on 2026-12-08, in the version this repository pins (Directory.Packages.props, global.json). The texts printed here and the license files were copied from those packages on 2026-12-13, and the links were checked on 2026-12-14. Nothing here was written from memory.

The .NET runtime is the one part whose exact version depends on where a build is made: a build can carry a later servicing version of .NET 11 than the one these texts were copied from (11.0.0). The version in use is named in the app, on About, in the card Build.

The packages read: Microsoft.NETCore.App.Runtime.win-x64 11.0.0; Microsoft.NETCore.App.Runtime.NativeAOT.win-x64 11.0.0 and runtime.win-x64.Microsoft.DotNet.ILCompiler 11.0.0, for the helper; Microsoft.WindowsAppSDK 2.7.0 with its component packages Base, Foundation, InteractiveExperiences, WinUI, Runtime, DWrite, Widgets, Search, AI and ML; Microsoft.Windows.AI.MachineLearning 2.5.96; Microsoft.Web.WebView2 1.0.3719.77; Microsoft.Windows.SDK.NET.Ref 10.0.26100.87; System.Numerics.Tensors 9.0.0; CommunityToolkit.WinUI.Controls.SettingsControls 8.3.261208 with CommunityToolkit.WinUI.Triggers, Helpers and Extensions 8.3.261208 and CommunityToolkit.Common 8.2.1.

A test package also carries Microsoft.WindowsAppRuntime.2.msix beside the DNS Guardian package: the Windows App Runtime, which the install script installs when it is missing. It is Microsoft's, under the Windows App SDK terms named above.

Whether the GPL's terms need an additional permission for the Microsoft components that are distributed under Microsoft's own terms is an open question for a lawyer (docs/store-release.md, release checklist).

## Not a component

Quad9 is a DNS service that DNS Guardian can set in Windows. No code or data of Quad9 is part of the app. DNS Guardian is not connected with Quad9.
