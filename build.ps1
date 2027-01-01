# Builds "Overtone.exe" with the compiler that ships with Windows.
$ErrorActionPreference = 'Stop'
$r = $PSScriptRoot
$out = $r # where Overtone.exe goes
New-Item -ItemType Directory -Force "$r\build" | Out-Null
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'; $md = 'C:\Windows\System32\WinMetadata'

# Icon 1: EQ bars that get shorter and read as a play button. Drawn by code, so there is no binary to keep.
. "$r\src\icon.ps1"; Save-Icon '1' "$r\build\icon.ico"

# The shaders, compiled by the part of Windows that does it for games.
Add-Type -Namespace EqGonBuild -Name Shader -MemberDefinition @"
[DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)] public static extern int D3DCompile(byte[] s, IntPtr n, string name, IntPtr d, IntPtr i, string entry, string target, uint a, uint b, out IntPtr code, out IntPtr err);
[DllImport("d3dcompiler_47.dll", CharSet = CharSet.Unicode)] public static extern int D3DWriteBlobToFile(IntPtr blob, string file, bool over);
"@
# Names of headphones and target curves, packed.
foreach ($s in 'phones', 'rigs') { $in = [IO.File]::ReadAllBytes("$r\src\$s.txt"); $o = [IO.File]::Create("$r\build\$s.gz"); $z = New-Object IO.Compression.GZipStream $o, ([IO.Compression.CompressionLevel]::Optimal); $z.Write($in, 0, $in.Length); $z.Close() }
foreach ($s in @('smooth')) {
  $hl = [IO.File]::ReadAllBytes("$r\src\$s.hlsl"); $code = [IntPtr]::Zero; $err = [IntPtr]::Zero
  if ([EqGonBuild.Shader]::D3DCompile($hl, [IntPtr]$hl.Length, $s, [IntPtr]::Zero, [IntPtr]::Zero, "main", "ps_2_0", 0, 0, [ref]$code, [ref]$err) -lt 0) { if ($err -ne [IntPtr]::Zero) { [void][EqGonBuild.Shader]::D3DWriteBlobToFile($err, "$r\build\$s-loi.txt", $true); Get-Content "$r\build\$s-loi.txt" }; throw "Build shader failed" }
  if ([EqGonBuild.Shader]::D3DWriteBlobToFile($code, "$r\build\$s.ps", $true) -lt 0) { throw "Write shader failed" }
}

& "$fw\csc.exe" /nologo /utf8output /codepage:65001 /optimize /platform:x64 /target:winexe /win32icon:"$r\build\icon.ico" /resource:"$r\src\Main.xaml,Main.xaml" /resource:"$r\build\smooth.ps,smooth.ps" /resource:"$r\build\phones.gz,phones.gz" /resource:"$r\build\rigs.gz,rigs.gz" /resource:"$r\src\en.txt,en.txt" /lib:"$fw\WPF" /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:"$fw\System.Runtime.dll" /r:"$fw\System.Runtime.WindowsRuntime.dll" /r:"$fw\System.Runtime.InteropServices.WindowsRuntime.dll" /r:"$md\Windows.Foundation.winmd" /r:"$md\Windows.Media.winmd" /r:"$md\Windows.Storage.winmd" /out:"$out\Overtone.exe" "$r\src\Core.cs" "$r\src\Tools.cs" "$r\src\Zone.cs" "$r\src\Graph.cs" "$r\src\Spectrum.cs" "$r\src\Backdrop.cs" "$r\src\NowPlaying.cs" "$r\src\Aurora.cs" "$r\src\App.cs" "$r\src\Extras.cs" "$r\src\Covers.cs" "$r\src\Gaze.cs" "$r\src\Targets.cs" "$r\src\Lyrics.cs" "$r\src\Match.cs" "$r\src\PlayMark.cs" "$r\src\Audio.cs" "$r\src\Tags.cs" "$r\src\Flac.cs" "$r\src\Library.cs" "$r\src\Music.cs" "$r\src\Copies.cs" "$r\src\Online.cs" "$r\src\Mood.cs" "$r\src\Order.cs" "$r\src\Bank.cs" "$r\src\Skin.cs" "$r\src\BigCover.cs" "$r\src\Translate.cs" "$r\src\Ice.cs" "$r\src\Still.cs" "$r\src\Rim.cs" "$r\src\Edge.cs" "$r\src\Pace.cs" "$r\src\Vu.cs" "$r\src\Lang.cs" "$r\src\Exact.cs"
if ($LASTEXITCODE) { throw 'Build app failed' }
Write-Host "Done: $out\Overtone.exe"
