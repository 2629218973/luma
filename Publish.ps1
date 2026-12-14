param([string]$Destination = (Join-Path $PSScriptRoot '../artifacts/Luma'))
$ErrorActionPreference='Stop'
$ffmpeg = (Get-Command ffmpeg.exe).Source
$probe = (Get-Command ffprobe.exe).Source
dotnet publish (Join-Path $PSScriptRoot Luma.csproj) -c Release -r win-x64 --self-contained true -o $Destination
if($LASTEXITCODE -ne 0){throw 'Build failed'}
$tools = New-Item -ItemType Directory -Path (Join-Path $Destination 'tools') -Force
Copy-Item -LiteralPath $ffmpeg,$probe -Destination $tools.FullName
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '映屿使用说明.txt') -Destination $Destination
$license = Join-Path (Split-Path (Split-Path $ffmpeg)) LICENSE
if(Test-Path -LiteralPath $license){Copy-Item -LiteralPath $license -Destination (Join-Path $tools.FullName 'FFmpeg-LICENSE.txt')}
