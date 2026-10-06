# WaFFL Live Scoring

This folder contains the publishing script for the WaFFL live-scoring page.  The page is a generated `index.html` file hosted in the `$web` container of an Azure Storage account.


## Configure Azure Storage

1. In the Azure portal, create a new storage account.
   - Blobs
   - Local 
2. Under **Data management**, open **Static website**.
3. Enable static website hosting.
4. Set the index document name to `index.html`, then save.
5. Create a SAS token that can create and overwrite blobs in the `$web`
   container.
6. Follow the instructions in `sas_token.txt` to create a SAS token for access to storage account.

`sas_token.txt` is a credential. Do not commit it, include it in logs, or share
it. Restrict its permissions and expiry to the minimum required.

The script uses a SAS token, so an interactive `az login` is not required for
scheduled runs. This does not bypass MFA; the SAS token itself grants the
configured storage permissions until it expires or is revoked.

## Schedule publishing

The scheduled task republishes the latest saved season. It does not refresh or
save the season itself.

1. Open 'Task Scheduler' on your windows desktop.
2. Select **Create Task**.
3. On **General**:
   - Name the task `Upload WaFFL Score`.
   - Select an account that can read the configured OneDrive season file and SAS
     token.
   - Enable **Run whether user is logged on or not** and **Run with highest
     privileges** if required by that account.
4. On **Triggers**, add the desired schedule. Hourly publishing is probably enough.
5. On **Actions**, add **Start a program** with:
   - **Program/script:** `powershell.exe`
   - **Arguments:**

     ```text
     -NoProfile -ExecutionPolicy Bypass -File "<path_to_source>\LiveScoring\upload_score.ps1"
     ```
6. Save the task, run it manually once, and check its **Last Run Result**.

