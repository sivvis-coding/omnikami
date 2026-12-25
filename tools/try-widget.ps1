# Installs the widget without a signature and looks for it where Game Bar does. For the machines of GitHub: it needs an administrator.
param([Parameter(Mandatory)] [string] $folder)
$ErrorActionPreference = 'Stop'
$msix = Get-ChildItem $folder -Recurse -Include *.msix, *.appx | Where-Object FullName -notmatch '\\Dependencies\\' | Select-Object -First 1
if (-not $msix) { throw 'There is no package' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($msix.FullName); $zip.Entries | ForEach-Object { "$($_.Length) $($_.FullName)" }; $zip.Dispose()
if (-not (Get-AppxPackage Microsoft.VCLibs.140.00 | Where-Object Architecture -eq X64)) {
    Add-AppxPackage "${env:ProgramFiles(x86)}\Microsoft SDKs\Windows Kits\10\ExtensionSDKs\Microsoft.VCLibs\14.0\Appx\Retail\x64\Microsoft.VCLibs.x64.14.00.appx"
}
Add-AppxPackage $msix.FullName -AllowUnsigned
$package = Get-AppxPackage SoraKami.Widget
$package | Format-List Name, PackageFullName, SignatureKind, Status

Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.ApplicationModel.AppExtensions.AppExtensionCatalog, Windows.ApplicationModel.AppExtensions, ContentType = WindowsRuntime]
$wait = [WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } | Select-Object -First 1
$all = $wait.MakeGenericMethod([Collections.Generic.IReadOnlyList[Windows.ApplicationModel.AppExtensions.AppExtension]]).Invoke($null, @([Windows.ApplicationModel.AppExtensions.AppExtensionCatalog]::Open('microsoft.gameBarUIExtension').FindAllAsync())).Result
$all | ForEach-Object { "widget: $($_.DisplayName) from $($_.Package.Id.Name)" }
if (-not ($all | Where-Object { $_.Package.Id.Name -eq 'SoraKami.Widget' })) { throw 'Windows does not list the widget' }

Start-Process "shell:AppsFolder\$($package.PackageFamilyName)!App"
Start-Sleep 10
$running = Get-Process SoraKami.Widget -ErrorAction SilentlyContinue
if (-not $running) {
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 1, 2; StartTime = (Get-Date).AddMinutes(-2) } -ErrorAction SilentlyContinue | Format-List TimeCreated, ProviderName, Message
    throw 'It does not stay open'
}
'It opens'
