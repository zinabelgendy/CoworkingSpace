# The visitor app's server on this PC

Four made-up workspaces with a busy front desk, to try the visitor app with.
Docker Desktop has to run. From the folder above this one:

```powershell
powershell -ExecutionPolicy Bypass -File CoWorkingSpace.Api.Examples\run.ps1
```

The server is then on `http://localhost:5199`, and `123456` signs in to any
number. Ctrl+C stops it. Start the app with it like this:

```sh
flutter run --dart-define=FLATSEAT_SERVER=http://localhost:5199
```

A phone on a USB cable (or an Android emulator) first needs
`adb reverse tcp:5199 tcp:5199`, so that its `localhost` is this PC.

- The database is a container of its own, `flatseat-examples-db`. The program
  refuses to write to any other database, so a workspace's is never touched.
- Running it again adds the bookings of the new days. To start over, remove
  the container: `docker rm -f flatseat-examples-db`.
- The places are in `ExampleWorkspaces.Data.cs`.
