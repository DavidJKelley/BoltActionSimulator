# Release

## Before you release

1. Run the [tests](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Build-and-Test).
2. Did anything change in the rules engine, the computer player's answers, or the online messages? Then raise `Protocol.Version` in `BoltAction.Core/Online/Contracts.cs`. Copies with different numbers cannot play each other.
3. Raise `<Version>` in `BoltAction.App/BoltAction.App.csproj`. For Android, raise `ApplicationVersion` and `ApplicationDisplayVersion` in `Mobile/Android/Android.csproj`.
4. If a button or window is new, describe it in `BoltAction.App/Help/Help.txt`, in `Mobile/Game/App/Help.txt` and in this wiki.

## Windows

```powershell
Installer\build-installer.ps1
```

This makes `Installer\Output\BoltActionSimulator-Setup-<version>.exe`, with the .NET runtime of your PC inside. Everything in `Data` goes into it, also armies that you saved there. Look through that folder first.

Put the file on GitHub under *Releases*, *Draft a new release*. The installer is not signed. A certificate for signing code would end the warning of Windows.

## Android

```powershell
Mobile\build-android.ps1
```

This makes `Mobile\Output\BoltAction-1.0.apk`. Keep a copy of `Mobile\Android\phone.keystore` in a safe place: a phone only takes an update that is signed with the same key. The file is not in the repository and must not be. Without it the script makes a new key.

## Server

In the folder `BoltAction.Api` run `deploy.ps1` with the name of the server that is there. Do this together with a new version of the game when `Protocol.Version` changed. See [Host a server](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Host-a-Server).

## iPhone

Not possible yet. See [Make the iPhone app](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Make-the-iPhone-App).

## This wiki

The pages are in the folder `Wiki` of the repository. Change them there, and then run

```powershell
.\publish-wiki.ps1
```

It copies them to the wiki on GitHub. A page that was changed on GitHub itself is overwritten, and pages that are not in the folder stay.
