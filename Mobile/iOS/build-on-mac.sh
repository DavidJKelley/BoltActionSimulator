#!/bin/bash
# Builds the iPhone app on a Mac and puts it on the connected iPhone.
# Needs: Xcode (opened once, signed in with an Apple ID under Settings > Accounts), and the .NET SDK from https://dot.net
#
#   ./build-on-mac.sh simulator            tries it in the simulator, without an Apple ID
#   ./build-on-mac.sh phone my.own.name    installs it on the connected iPhone. my.own.name is the identifier
#                                          of the app: the same one as in the Xcode project that made the profile (see the README)
set -e
here="$(cd "$(dirname "$0")" && pwd)"
# The .NET version has to fit the version of Xcode. The newest of both belong together
net="net$(cd / && dotnet --version | cut -d. -f1).0"
cd /    # away from global.json, which is for the PC
dotnet workload list | grep -q '^ios' || sudo dotnet workload install ios
common=(-p:PhoneNet="$net" -p:RestoreSources=https://api.nuget.org/v3/index.json --artifacts-path "$HOME/BoltActionBuild")
case "$1" in
  simulator) dotnet build "$here/iOS.csproj" -c Debug -t:Run "${common[@]}" ;;
  phone) [ -n "$2" ] || { echo "Give the identifier of the app as well, for example: $0 phone my.own.name"; exit 1; }
         dotnet build "$here/iOS.csproj" -c Release -t:Run -p:RuntimeIdentifier=ios-arm64 -p:ApplicationId="$2" "${common[@]}" ;;
  *) echo "Usage: $0 simulator | phone my.own.name"; exit 1 ;;
esac
