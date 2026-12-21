# DropLink

Send files between two Windows PCs or between a Windows PC and an Android device over a local network. Either device can send files once paired. One Windows PC hosts each session.

**[Download DropLink 1.1 for Android](downloads/DropLink.apk?raw=true)** · [SHA-256 checksum](downloads/SHA256SUMS) · [Build for Windows](#build-for-windows)

The Android APK requires Android 10 or later. The Windows app is a native WinForms project targeting Windows x64. Build it from the included source to host a session.

## Share files

1. Connect both devices to the same trusted Wi-Fi or Ethernet network.
2. Open DropLink on Windows and select **Start hosting**.
3. On Android, install the APK, open DropLink and tap **Find nearby PCs**. On a second Windows PC, select **Find PCs**. You can also enter the host's IPv4 address manually.
4. Connect and compare all ten characters of the pairing code. Approve on both devices only if the codes match.
5. Choose files on either device or drag files onto the Windows app. The receiver approves each incoming file.

Files arrive in `Downloads/DropLink`. Keep the apps open during transfers. Disconnecting stops unfinished transfers. Start hosting again to pair a different device.

## Network and security

- Discovery uses UDP port 48772. Transfers use TCP port 48772. Allow DropLink on private networks only. Guest Wi-Fi may prevent devices from reaching one another.
- The app uses local IPv4 connections. It requires no account, cloud storage, or Windows file sharing.
- The transfer protocol uses ephemeral P-256 key agreement, HKDF-SHA256 and AES-GCM. It relies on comparing the pairing code and has not been independently audited. Use it on trusted networks only.
- The APK is signed by the project developer. The signing key is private. A build signed with your own key cannot update the published APK in place.

## Build for Windows

Install a .NET SDK with .NET 10 Windows desktop targeting support. From the repository root in PowerShell, run

```powershell
dotnet publish Windows/DropLink.csproj -c Release -o Build -p:DebugType=None
```

Run `Build/DropLink.exe`.

## Build for Android

Use Windows, JDK 21, Android SDK Platform 36 and Build Tools 37.0.0. Set `JAVA_HOME` and `ANDROID_HOME`, and put the JDK bin directory on your PATH. From the repository root run

```powershell
.\Android\build.ps1
```

The script prompts for a local development keystore password and creates a key under your user profile on first use. It writes the signed APK to `Build/DropLink.apk`. Keep your signing material outside the repository.

## Tests

Close any running host before running these loopback tests from the repository root on Windows.

```powershell
Set-Location Tests
javac -d . ../Android/Peer.java ../Android/Channel.java ../Android/Discovery.java Probe.java DiscoveryTest.java
$packet = dotnet run -c Release -- --discovery | Select-Object -Last 1
java -cp . local.droplink.DiscoveryTest "$packet"
dotnet run -c Release --no-build
```

The tests cover discovery through an emulator address, pairing, two-way file integrity, empty files and declined transfers using Windows and Java clients. They run locally and do not exercise a physical Android device.

