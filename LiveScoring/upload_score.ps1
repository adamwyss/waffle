# 1. Define file paths dynamically using the script folder
$filePath = Join-Path $PSScriptRoot "index.html"
$tokenPath = Join-Path $PSScriptRoot "sas_token.txt"

# 2. Get the current timestamp and update the html file
$wafflscorePath = Join-Path $PSScriptRoot "bin\Debug\wafflscore.exe"
& $wafflscorePath --output $filePath

# 3. Load the SAS token from your file and trim any hidden spaces
$sasToken = (Get-Content -Path $tokenPath -Raw).Trim()

# 4. Inject the token straight into memory environment variables (hiding it from the CMD line)
$env:AZURE_STORAGE_SAS_TOKEN = $sasToken

# 5. Upload using the CLI (Notice we completely removed the --sas-token flag here)
az storage blob upload --account-name waffl --container-name '$web' --file $filePath --name index.html --overwrite

# 6. Clean up the environment variable out of memory when finished
Remove-Item Env:\AZURE_STORAGE_SAS_TOKEN
