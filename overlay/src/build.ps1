# Builds FloorPrices.exe with the C# compiler that is part of Windows. Nothing to install.
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot; $out = Split-Path $src
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$gac = 'C:\Windows\Microsoft.NET\assembly\GAC_MSIL'
function Find-Assembly($n) { (Get-ChildItem "$gac\$n" -Recurse -Filter "$n.dll" | Select-Object -First 1).FullName }
$refs = @('System.Runtime','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime','System.Threading.Tasks','System.IO.Compression' | ForEach-Object { Find-Assembly $_ })
$refs += 'Foundation','Media','Graphics','Globalization','Storage','Security' | ForEach-Object { "C:\Windows\System32\WinMetadata\Windows.$_.winmd" }
$refs += 'System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Web.Extensions.dll','Microsoft.CSharp.dll'
$a = @('/nologo','/target:winexe','/platform:x64','/optimize+',"/out:$out\FloorPrices.exe","/win32manifest:$src\app.manifest") + ($refs | ForEach-Object { "/r:$_" })
if (Test-Path "$src\icons.zip") { $a += "/resource:$src\icons.zip,icons.zip" }
if (Test-Path "$src\app.ico") { $a += "/win32icon:$src\app.ico" }
& "$fw\csc.exe" $a "$src\Prices.cs" "$src\Reader.cs" "$src\Tags.cs" "$src\Program.cs"
if ($LASTEXITCODE) { exit 1 }
"Built $out\FloorPrices.exe"
