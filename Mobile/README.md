# Bolt Action on a phone

The same game as on Windows, for Android phones and iPhones: the rules, the computer opponent, the army books, the armies, the battlefields and the match files are the same.
It needs no server, except to play a person or to share results.
Not in it: SIMULATE and TOURNAMENT, which play many games at once. One game that the computer plays alone can be watched with AUTO-PLAY.

Also not in it:

- saving the 3D film as a video;
- reading a PDF that consists of pictures only (Windows' own text recognition does that on a PC);
- changing `RuleSettings.xml`, or adding your own ground pictures;
- carrying on with a game against the computer after the phone has closed the app. An online game can be carried on.

## Android

`.\build-android.ps1` makes `Output\BoltAction-1.0.apk`. It takes a few minutes and downloads nothing.
Copy the file to the phone, tap it, and allow the app you opened it with to install apps. It needs Android 8 or newer and an up-to-date Android System WebView.

- Android may warn about an app from outside its store. That is expected: the file is signed with a key of this project, not with one that Google knows.
- For an update, raise `ApplicationVersion` (a whole number) and `ApplicationDisplayVersion` in `Android\Android.csproj`. Keep a copy of `Android\phone.keystore`: a phone only takes an update signed with the same key. It is not checked into Git. Without it the script makes a new key, and the old app has to be removed from the phone first, with the armies saved in it.
- The password of that key is in the project file, so it is good for your own phones only. Google Play needs a key of your own.

## iPhone

The project is written and its code compiles on this PC, but **there is no iPhone app yet, and it has never been run on an iPhone or in the simulator**.
Apple's tools only run on a Mac. You do not have to own one: a build service can rent you one for the few minutes that a build takes.

### Without a Mac

Two things are needed: a Mac somewhere that makes the app, and a way to put the app on the iPhone.

**1. The build.** GitHub Actions is one such service. The repository is on GitHub already, and GitHub's Mac can make the app from it.

- GitHub's usual build computers are [free for public repositories](https://docs.github.com/en/billing/concepts/product-billing/github-actions), and this one is public. A private one has 2,000 minutes a month on the free plan, and a minute on a Mac counts as ten. GitHub's prices were changing in 2026, so look at that page first.
- The instructions for GitHub's Mac (a file in `.github/workflows`) **have not been written yet**. They depend on the way you choose below.
- .NET and Xcode have to fit together. Each version of .NET for iOS [asks for one version of Xcode](https://learn.microsoft.com/dotnet/ios/troubleshooting/xcode-requirement), so the build has to choose both.

**2. The way onto the iPhone.**

| | TestFlight (recommended) | Sideloadly |
|---|---|---|
| Costs | Apple Developer Program, 99 dollars a year | nothing |
| The app works for | [90 days per build](https://developer.apple.com/help/app-store-connect/test-a-beta-version/testflight-overview/) | [7 days](https://sideloadly.io), then it has to be installed again |
| Others can play too | yes: up to 100 people of your own team, and up to 10,000 others after a possible review by Apple | no, only your own iPhone |
| You need | an app record and a certificate at Apple; the certificate can be made on Windows with OpenSSL | the iPhone on a cable, iTunes from Apple's own site, and at most [3 such apps](https://sideloadly.io/faq) on the phone |
| Mind | the certificate goes into the repository's *secrets*, never into a file | it is not Apple's program, and it asks for your Apple ID; consider a separate Apple ID for it |

Apple only takes uploads made with [Xcode 26 or newer](https://developer.apple.com/news/upcoming-requirements/?id=04282026a).
These facts were looked up on 29 December 2026, and none of the steps has been tried with this game.

### With a Mac

`iOS/build-on-mac.sh` does the work. It has not been run yet either. It needs Xcode, the .NET SDK from https://dot.net (the newest of both belong together), an Apple ID and this whole folder.

1. `Mobile/iOS/build-on-mac.sh simulator` tries the game in the simulator. It needs no Apple ID.
2. For the phone, Apple wants a profile. Make a new, empty iOS app in Xcode, choose your Apple ID as its team, and give it an identifier of your own, such as `com.yourname.boltaction`. Run it once on the connected iPhone.
3. `Mobile/iOS/build-on-mac.sh phone com.yourname.boltaction` puts the game in its place. With a free Apple ID it works for 7 days.

## What has been tried

- In a browser on this PC, at the sizes of small and large phones, a phone on its side and a tablet: a whole game, the builders, the 3D film, settings and help, and a whole online game between two copies.
- The Android file was built and its signature checked. It has not been installed on a phone yet.
- Not tried: choosing a file from the phone (Upload, IMPORT and OPEN MATCH), sending a file to another app, sound on a phone, a phone against a Windows computer, and everything on an iPhone.

## App stores

The unit lists and points come from Warlord Games' books, and Bolt Action is their name. Ask them before you put the game in a public store.

## How it is made

| Where | What |
|---|---|
| `Game` | The phone game. It takes the source files of `BoltAction.Core` and `BoltAction.App` as they are |
| `Game\Shim` | Stands in for the parts of WPF that those files use, and tells the page what to show |
| `Game\Layouts` | The screens, laid out for a phone |
| `Game\App` | What is different from Windows: files, sound, help, and the 3D film with WebGL |
| `Game\Web` | The page that shows it all and takes the taps |
| `Android`, `iOS` | A window with a web view for each kind of phone, and what needs the phone itself: sharing, links, the back button |
| `Preview` | The phone game in a browser on this PC: `dotnet run --project Preview` in this folder, then open http://localhost:5178 and make the window narrow |

A change to the rules, the computer opponent or the books on Windows is in the phone game after the next build. A new button or window on Windows needs its place in `Game\Layouts` as well.

It is built for .NET 9, because this PC has everything for that and nothing had to be downloaded. Microsoft no longer supports .NET 9. `PhoneNet` in `Directory.Build.props` and the version in `global.json` choose another one.
