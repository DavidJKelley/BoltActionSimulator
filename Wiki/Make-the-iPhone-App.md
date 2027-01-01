# Make the iPhone app

The iPhone project is written and its code compiles, but no app has been made from it yet, and it has never run on an iPhone or in the simulator. Apple's tools only run on a Mac. You do not have to own one.

## Without a Mac

Two things are needed.

1. **A Mac that makes the app.** A build service such as GitHub Actions can rent you one for the minutes a build takes. The instructions for it, a file in `.github/workflows`, have not been written yet. The version of Xcode has to [fit the version of .NET](https://learn.microsoft.com/dotnet/ios/troubleshooting/xcode-requirement).
2. **A way onto the iPhone.**

| | TestFlight | Sideloadly |
|---|---|---|
| Costs | Apple Developer Program, 99 dollars a year | nothing |
| The app works for | 90 days per build | 7 days, then it has to be installed again |
| Others can play too | yes | no, only your own iPhone |

This repository is public. Certificates and passwords belong in the repository's *secrets* at GitHub, never in a file.

## With a Mac

It needs Xcode, the .NET SDK, an Apple ID and the whole repository. The script has not been run yet either.

1. `Mobile/iOS/build-on-mac.sh simulator` tries the game in the simulator.
2. Make a new, empty iOS app in Xcode, choose your Apple ID as its team, and give it an identifier of your own such as `com.yourname.boltaction`. Run it once on the connected iPhone.
3. `Mobile/iOS/build-on-mac.sh phone com.yourname.boltaction` puts the game in its place.

`Mobile/README.md` has the details, with the prices and limits looked up in December 2026.
