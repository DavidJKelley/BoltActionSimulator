# Host a server

The server is the small web API in `BoltAction.Api`. It connects two players, keeps their decisions and makes the dice. It also collects shared results from players who agreed. The game works without it. It does not know the rules.

## On your own computer

To try it:

```powershell
dotnet run --project BoltAction.Api
```

The address is `http://localhost:5080`, which only this computer can reach. For another computer in your home network, start it with

```powershell
dotnet run --project BoltAction.Api -- --urls http://0.0.0.0:5080
```

and enter `http://` with this computer's address in the network and `:5080`. Windows may ask whether the program may use the network. Over the internet the game only accepts addresses that start with `https://`.

To play both sides yourself, start the game twice, the second time as somebody else:

```powershell
dotnet run --project BoltAction.App -- --player 2
```

## On Azure

It is made for Azure App Service: one small web app, without a database. You need an Azure account and the Azure command line tools.

1. Sign in: `az login`
2. In the folder `BoltAction.Api`: `.\deploy.ps1 -Name a-name-of-your-own` (add `-Location` for a region near you)
3. Both players enter `https://a-name-of-your-own.azurewebsites.net` as the server.

- The free plan (F1) has a daily limit on processor time. The app goes to sleep when nobody plays, so the first call can be slow.
- `-Sku B1` costs money every month and has no daily limit. Check Azure's price calculator.
- Run it as **one** instance. Players and matches are kept in memory and in files.
- `az group delete --name bolt-action` removes everything again, including the games.

## Settings

| Setting | Meaning | Usual value |
|---|---|---|
| `StoreFolder` | Where players and matches are kept | beside the program, or the app's own storage on Azure |
| `HoldSeconds` | How long a call may wait for news | 20 |
| `ResultsKey` | Opens the single shared results. Choose a long one and keep it to yourself | none: nobody can read them |
| `RequestsPerMinute` | The most calls from one address | 1200 |

Finished matches are deleted after an hour, offers after a day, and games that nobody plays after 14 days. Shared results are kept until you delete them, 50,000 at most.

On Azure, set the key with `.\deploy.ps1 -Name a-name-of-your-own -ResultsKey a-long-secret`. Later calls without it keep the key. See [Share results](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Share-Results) for reading them.

After a change to the rules engine, deploy the server again. See [Release](https://github.com/DavidJKelley/BoltActionSimulator/wiki/Release).
