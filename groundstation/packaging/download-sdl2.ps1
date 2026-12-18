$ErrorActionPreference = "Stop"

$version = "2.32.10"
$expectedHash = "af347939395a58b365846aaea27391e69f9ec9d4dd650d6ac40802159b418a6e"
$archiveName = "SDL2-devel-$version-VC.zip"
$url = "https://github.com/libsdl-org/SDL/releases/download/release-$version/$archiveName"
$temporaryDirectory = Join-Path ([System.IO.Path]::GetTempPath()) "bajols-sdl2-$PID"
$publishDirectory = "package-publish"

if (!(Test-Path $publishDirectory)) {
    throw "The published application directory is missing."
}

New-Item -ItemType Directory -Path $temporaryDirectory | Out-Null
try {
    $archivePath = Join-Path $temporaryDirectory $archiveName
    Invoke-WebRequest -Uri $url -OutFile $archivePath

    $actualHash = (Get-FileHash -Path $archivePath -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actualHash -ne $expectedHash) {
        throw "The SDL2 archive SHA-256 does not match the expected value."
    }

    Expand-Archive -Path $archivePath -DestinationPath $temporaryDirectory
    $dllPath = Join-Path $temporaryDirectory "SDL2-$version\lib\x64\SDL2.dll"
    if (!(Test-Path $dllPath)) {
        throw "The SDL2 x64 runtime DLL is missing from the archive."
    }

    Copy-Item -Path $dllPath -Destination (Join-Path $publishDirectory "SDL2.dll")
}
finally {
    Remove-Item -LiteralPath $temporaryDirectory -Recurse -Force
}
