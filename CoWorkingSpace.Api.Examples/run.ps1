# Starts the server of the visitor app on this PC, with example workspaces:
#   powershell -ExecutionPolicy Bypass -File CoWorkingSpace.Api.Examples\run.ps1
# Docker Desktop has to run. Stop it with Ctrl+C; the database stays for the
# next time. It never touches the database of a workspace. See README.md.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$container = 'flatseat-examples-db'

# Made up the first time, and only kept on this PC (.local is not in git).
$file = Join-Path $root '.local\examples-db-password'
if (-not (Test-Path $file)) {
    New-Item -ItemType Directory -Force (Split-Path $file) | Out-Null
    "$([guid]::NewGuid())-Aa1" | Out-File -Encoding ascii -NoNewline $file
}
$password = Get-Content $file

if (docker ps -aq --filter "name=^$container$") {
    docker start $container | Out-Null
} else {
    $env:MSSQL_SA_PASSWORD = $password
    docker run -d --name $container -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD -e MSSQL_PID=Express `
        --memory 1500m -p 127.0.0.1:14334:1433 mcr.microsoft.com/mssql/server:2022-latest | Out-Null
    Remove-Item Env:MSSQL_SA_PASSWORD
}
if ($LASTEXITCODE -ne 0) { throw 'The database did not start. Is Docker Desktop running?' }

${env:ConnectionStrings__Default} = "Server=127.0.0.1,14334;Database=FlatseatExamples;User Id=sa;Password=$password;TrustServerCertificate=True"
$env:Jwt__Key = "$([guid]::NewGuid())$([guid]::NewGuid())"
$env:Pin__Pepper = "$([guid]::NewGuid())"
$env:Visitors__Enabled = 'true'
$env:Visitors__TestCode = '123456'

dotnet run --project (Join-Path $root 'CoWorkingSpace.Api.Examples')
if ($LASTEXITCODE -ne 0) { throw 'The examples could not be made.' }
dotnet run --project (Join-Path $root 'CoWorkingSpace.Api') --launch-profile http
