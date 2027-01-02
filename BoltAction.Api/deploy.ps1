<#
.SYNOPSIS
Puts the Bolt Action API on Azure App Service, or a new version of it on the one that is there.

.EXAMPLE
az login
.\deploy.ps1 -Name my-bolt-action

.NOTES
Creates in the subscription "az account show" names: the resource group, a free (F1) Linux plan and a web app. Remove everything with
    az group delete --name <the resource group>
#>
param(
    # Part of the address: https://<Name>.azurewebsites.net. Has to be unique in Azure.
    [Parameter(Mandatory)][ValidatePattern('^[a-z0-9][a-z0-9-]{1,58}[a-z0-9]$')][string]$Name,
    [string]$Location = 'eastus',
    [string]$ResourceGroup = 'bolt-action',
    # F1 is free. B1 costs money every month, and has no daily limit on processor time.
    [ValidateSet('F1', 'B1')][string]$Sku = 'F1',
    # Opens the single results that players shared: choose a long one and keep it to yourself. Without it nobody can read them. Leave it out later to keep the one that is set.
    [ValidateLength(20, 200)][string]$ResultsKey
)
$ErrorActionPreference = 'Stop'

function Invoke-Checked([string]$What, [scriptblock]$Command) {
    Write-Host $What
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$What failed." }
}

$out = Join-Path ([IO.Path]::GetTempPath()) "bolt-action-api-$PID"
try {
    Invoke-Checked 'Building the API' { dotnet publish "$PSScriptRoot\BoltAction.Api.csproj" -c Release -o "$out\site" --nologo -v quiet }
    # tar writes the forward slashes that Linux needs; Compress-Archive in Windows PowerShell does not
    Invoke-Checked 'Packing it' { & "$env:SystemRoot\System32\tar.exe" -a -c -f "$out\api.zip" -C "$out\site" . }

    $exists = az webapp list --query "[?name=='$Name'].name" --output tsv
    if ($LASTEXITCODE -ne 0) { throw 'Sign in first: az login' }
    if (-not $exists) {
        Invoke-Checked 'Creating the resource group' { az group create --name $ResourceGroup --location $Location --output none }
        Invoke-Checked "Creating the $Sku plan" { az appservice plan create --name "$Name-plan" --resource-group $ResourceGroup --location $Location --is-linux --sku $Sku --output none }
        Invoke-Checked 'Creating the web app' { az webapp create --name $Name --resource-group $ResourceGroup --plan "$Name-plan" --runtime 'DOTNETCORE:10.0' --https-only true --output none }
    }
    if ($ResultsKey) { Invoke-Checked 'Setting the key for the results' { az webapp config appsettings set --name $Name --resource-group $ResourceGroup --settings "ResultsKey=$ResultsKey" --output none } }
    Invoke-Checked 'Sending the API to Azure' { az webapp deploy --name $Name --resource-group $ResourceGroup --src-path "$out\api.zip" --type zip --output none }
    Write-Host "Done. Both players enter this as the server: https://$Name.azurewebsites.net"
}
finally { if (Test-Path $out) { Remove-Item $out -Recurse -Force } }
