# get location of the wafflscore executable
$wafflscorePath = Join-Path $PSScriptRoot "bin\Debug\wafflscore.exe"

# load the SAS token from file and inject into mem env vars.
$tokenPath = Join-Path $PSScriptRoot "sas_token.txt"
$sasToken = (Get-Content -Path $tokenPath -Raw).Trim()
$env:AZURE_STORAGE_SAS_TOKEN = $sasToken

# desktop output and upload
$filePath = Join-Path $PSScriptRoot "index.html"
& $wafflscorePath --output $filePath
az storage blob upload --account-name waffl --container-name '$web' --file $filePath --name index.html --overwrite


# mobile output and upload
$mobileFilePath = Join-Path $PSScriptRoot "mobile.html"
& $wafflscorePath --output $mobileFilePath --template mobile
az storage blob upload --account-name waffl --container-name '$web' --file $mobileFilePath --name mobile.html --overwrite

# clean up env var
Remove-Item Env:\AZURE_STORAGE_SAS_TOKEN
