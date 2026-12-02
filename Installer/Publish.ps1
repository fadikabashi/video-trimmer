param(
    [Parameter(Mandatory)] [string] $FFmpegDirectory,
    [string] $Dotnet = 'dotnet',
    [string] $Iscc
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$bin = (Resolve-Path -LiteralPath $FFmpegDirectory).Path
$release = Join-Path $root 'artifacts/win-x64'
$ffmpegLicense = Join-Path (Split-Path $bin -Parent) 'LICENSE.txt'
foreach ($required in @((Join-Path $bin 'ffmpeg.exe'), (Join-Path $bin 'ffprobe.exe'), $ffmpegLicense)) {
    if (!(Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing release input $required" }
}

& $Dotnet publish (Join-Path $root 'VideoTrimmer.csproj') -c Release -r win-x64 --self-contained true -o $release "-p:FFmpegDirectory=$bin"
if ($LASTEXITCODE) { throw 'Publish failed.' }

$licenses = New-Item -ItemType Directory -Force -Path (Join-Path $release 'licenses')
Copy-Item -LiteralPath (Join-Path $root 'THIRD-PARTY.md') -Destination $release
Copy-Item -LiteralPath $ffmpegLicense -Destination (Join-Path $licenses 'FFmpeg-LICENSE.txt')
& (Join-Path $bin 'ffmpeg.exe') -version | Set-Content -LiteralPath (Join-Path $licenses 'FFmpeg-build.txt')
if ($LASTEXITCODE) { throw 'FFmpeg could not start.' }

$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget/packages' }
$toolkit = Join-Path $packages 'communitytoolkit.mvvm/8.4.0'
Copy-Item -LiteralPath (Join-Path $toolkit 'License.md') -Destination (Join-Path $licenses 'CommunityToolkit-LICENSE.md')
Copy-Item -LiteralPath (Join-Path $toolkit 'ThirdPartyNotices.txt') -Destination (Join-Path $licenses 'CommunityToolkit-NOTICES.txt')

$dotnetExecutable = (Get-Command $Dotnet).Source
$dotnetRoot = Split-Path $dotnetExecutable -Parent
Copy-Item -LiteralPath (Join-Path $dotnetRoot 'LICENSE.txt') -Destination (Join-Path $licenses 'dotnet-LICENSE.txt')
Copy-Item -LiteralPath (Join-Path $dotnetRoot 'ThirdPartyNotices.txt') -Destination (Join-Path $licenses 'dotnet-NOTICES.txt')
$videoLan = @{
    'VLC-COPYING'       = 'https://raw.githubusercontent.com/videolan/vlc/3.0.21/COPYING'
    'VLC-COPYING.LIB'   = 'https://raw.githubusercontent.com/videolan/vlc/3.0.21/COPYING.LIB'
    'LibVLCSharp-LICENSE' = 'https://raw.githubusercontent.com/videolan/libvlcsharp/3.10.2/LICENSE'
}
foreach ($name in $videoLan.Keys) {
    $file = Join-Path $licenses $name
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) {
        Invoke-WebRequest -Uri $videoLan[$name] -OutFile $file
    }
}

if ($Iscc) {
    & $Iscc /Qp (Join-Path $PSScriptRoot 'VideoTrimmer.iss')
    if ($LASTEXITCODE) { throw 'Installer compilation failed.' }
}
