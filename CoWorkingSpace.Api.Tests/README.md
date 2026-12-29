# Tests of the server

They use a real SQL Server, never the one of a workspace. Start an empty one
that is only for tests (Docker Desktop has to run):

```sh
docker run -d --name flatseat-visitor-test-db -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD='<a password>' \
  -e MSSQL_PID=Express --memory 1500m -p 127.0.0.1:14333:1433 mcr.microsoft.com/mssql/server:2022-latest
```

Then say where it is, and run them:

```sh
export TEST_SQL='Server=127.0.0.1,14333;User Id=sa;Password=<a password>;TrustServerCertificate=True'
dotnet test
```

The tests delete and make their own databases there (`FlatseatVisitorTests…`).
`Rules` needs no database: `dotnet test --filter "FullyQualifiedName~Tests.Rules"`.
