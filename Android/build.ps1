# Build on Windows with a JDK and Android SDK.
param(
    [string]$Sdk = $env:ANDROID_HOME,
    [string]$ToolsVersion = "37.0.0",
    [string]$KeyStore = "$HOME\.android\droplink-dev.p12"
)
$ErrorActionPreference = "Stop"
if (!$Sdk) { $Sdk = $env:ANDROID_SDK_ROOT }
if (!$Sdk) { throw "Set ANDROID_HOME or pass -Sdk with your Android SDK folder." }
$tools = Join-Path $Sdk "build-tools\$ToolsVersion"
$jar = Join-Path $Sdk 'platforms\android-36\android.jar'
if (!(Test-Path $jar)) { throw "Install the Android 36 platform." }
if (!(Test-Path "$tools\d8.bat")) { throw "Install Android build tools $ToolsVersion." }
$KeyStore = [IO.Path]::GetFullPath($KeyStore)
$out = Join-Path $PSScriptRoot '..\Build'
$stage = Join-Path ([IO.Path]::GetTempPath()) ("DropLink-" + [Guid]::NewGuid())
New-Item -ItemType Directory -Force "$stage\classes","$stage\dex",$out | Out-Null
Push-Location $PSScriptRoot
try {
    javac --release 11 -cp $jar -d "$stage\classes" Main.java Peer.java Channel.java Discovery.java
    if ($LASTEXITCODE) { throw "Java compilation failed" }
    $files = (Get-ChildItem "$stage\classes" -Recurse -Filter *.class).FullName
    & "$tools\d8.bat" --min-api 29 --lib $jar --output "$stage\dex" $files
    if ($LASTEXITCODE) { throw "DEX conversion failed" }
    & "$tools\aapt2.exe" link -I $jar --manifest AndroidManifest.xml -o "$stage\raw.apk"
    if ($LASTEXITCODE) { throw "Resource linking failed" }
    jar uf "$stage\raw.apk" -C "$stage\dex" classes.dex
    if ($LASTEXITCODE) { throw "Packaging failed" }
    & "$tools\zipalign.exe" -f 4 "$stage\raw.apk" "$stage\aligned.apk"
    if ($LASTEXITCODE) { throw "Alignment failed" }
    if (!(Test-Path $KeyStore)) {
        New-Item -ItemType Directory -Force (Split-Path $KeyStore) | Out-Null
        keytool -genkeypair -keystore $KeyStore -alias droplink -keyalg RSA -keysize 3072 -validity 10000 -dname "CN=DropLink Development"
        if ($LASTEXITCODE) { throw "Key creation failed" }
    }
    & "$tools\apksigner.bat" sign --ks $KeyStore --out "$out\DropLink.apk" "$stage\aligned.apk"
    if ($LASTEXITCODE) { throw "Signing failed" }
    & "$tools\apksigner.bat" verify --verbose "$out\DropLink.apk"
    if ($LASTEXITCODE) { throw "Signature verification failed" }
} finally {
    Pop-Location
    if ((Split-Path $stage -Leaf) -match '^DropLink-[a-f0-9-]{36}$' -and (Split-Path $stage -Parent) -eq [IO.Path]::GetTempPath().TrimEnd('\')) {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
}
