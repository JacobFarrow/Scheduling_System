# Putting the app on Azure

The live site runs the **`main`** branch (no test accounts or sample data) on two Azure services, paid from
your monthly Azure credits:

| Piece | Azure service | Roughly |
|---|---|---|
| The app | **App Service** (Linux, **Basic B1** plan) | ~$13 / month |
| The data | **Azure SQL Database** (**Basic**, 5 DTU) | ~$5 / month |

Prices change and vary by region, so check the [Azure pricing calculator](https://azure.microsoft.com/pricing/calculator/)
before you start. Don't use the **Free (F1)** App Service plan: it only allows a handful of live connections and
60 CPU minutes a day, which isn't enough for this app.

> **On your own PC nothing changes.** The app still uses a SQLite file there. Only the live site uses Azure SQL,
> because `appsettings.Production.json` sets `"Database": { "Provider": "SqlServer" }`.

---

## 1. Make a resource group

A resource group is a folder in Azure that holds everything for the app, so it's easy to find (and to delete).

1. Sign in to the [Azure portal](https://portal.azure.com) with the account that has the credits.
2. Search for **Resource groups** → **Create**.
3. Pick the subscription with your credits, name it e.g. `team-schedule-rg`, and choose a region near you
   (e.g. **West US 2** or **West US 3** for Mountain time). Use this same region for everything below.
4. **Review + create** → **Create**.

## 2. Create the database

1. Search for **SQL databases** → **Create**.
2. **Basics**
   - Resource group: `team-schedule-rg`
   - Database name: `teamschedule`
   - Server: **Create new**
     - Server name: something unique, e.g. `team-schedule-sql` (it becomes `team-schedule-sql.database.windows.net`)
     - Location: your region
     - Authentication method: **Use SQL authentication**
     - Server admin login: e.g. `scheduleadmin`, and a long, strong password. **Save it in a password manager**;
       you'll need it once in step 4.
   - Want to use SQL elastic pool? **No**
   - Workload environment: **Development**
   - Compute + storage: **Configure database** → **Basic** (5 DTUs, 2 GB) → **Apply**.
     *(Azure also offers a free serverless SQL database per subscription. It works too, but it pauses when idle,
     so the first sign-in of the day can take about a minute. Basic avoids that.)*
   - Backup storage redundancy: **Locally-redundant** (cheapest)
3. **Networking**
   - Connectivity method: **Public endpoint**
   - **Allow Azure services and resources to access this server: Yes** (this lets the App Service reach it)
   - Add current client IP address: **No** (only needed if you want to look at the data from your PC)
4. **Review + create** → **Create**. It takes a few minutes.

## 3. Create the App Service (the website)

1. Search for **App Services** → **Create** → **Web App**.
2. **Basics**
   - Resource group: `team-schedule-rg`
   - Name: e.g. `team-schedule` (the site will be `https://team-schedule.azurewebsites.net`, or a similar
     address Azure shows you)
   - Publish: **Code**
   - Runtime stack: **.NET 10 (LTS)**
   - Operating System: **Linux**
   - Region: your region
   - Pricing plan: create a new Linux plan and pick **Basic B1**
3. **Review + create** → **Create**.

## 4. Set up the App Service

Open the new App Service, then:

1. **Settings → Environment variables → Connection strings → Add**
   - Name: `ConnectionString` (exactly this)
   - Value: go to your SQL database → **Settings → Connection strings → ADO.NET (SQL authentication)**, copy it,
     and replace `{your_password}` with the admin password from step 2
   - Type: **SQLAzure**
   - **Apply**, then **Apply** again at the bottom and **Confirm**.

   This is the only place the database password lives. It's never in the code or on GitHub.
2. **Settings → Configuration → General settings**
   - **SCM Basic Auth Publishing Credentials: ticked** (lets GitHub upload new versions with the publish profile)
   - **Always on: ticked** (so the site doesn't fall asleep)
   - **Session affinity: ticked** (keeps each person on the same server)
   - **HTTPS only: ticked**, both minimum TLS versions **1.2**
   - HTTP version: leave **1.1**. FTP state: **Disabled** (the app doesn't use FTP).
   - There's no web sockets switch on a Linux App Service: they're always on, which the app needs.
   - Check the **Stack settings** tab shows **.NET 10**, then press **Apply** and confirm.
3. *(Optional)* If your team isn't on Mountain time, add an **App setting** `TimeZone` with your time zone
   (e.g. `Pacific Standard Time` or `America/Los_Angeles`).
4. *(Optional)* Set up account emails with **Azure Communication Services**:
   - Create an Azure Communication Services resource in the same subscription, then create an Email Communication
     Service and connect a verified sender domain or Azure-managed domain. Use the sender address that Azure gives you.
   - In the Communication Services resource, copy its **connection string** (keep it secret).
   - Add these two **App settings** to the App Service:
     - `Email__ConnectionString` = the Communication Services connection string
     - `Email__SenderAddress` = the verified sender address, such as `DoNotReply@...azurecomm.net`
   - Save the settings and restart the App Service. New employee and supervisor accounts will then receive their
     sign-in link and temporary password. If these settings are absent or email fails, the supervisor sees the
     details in the app so they can pass them on manually.

## 5. Connect GitHub so pushes to `main` go live

1. In the App Service **Overview**, click **Download publish profile**. It's a small file with an upload password
   in it: don't share it or commit it.
2. In GitHub, open the repository → **Settings → Secrets and variables → Actions**.
   - **Secrets** tab → **New repository secret**: name `AZURE_WEBAPP_PUBLISH_PROFILE`, value = the whole contents
     of the downloaded file. Then delete the file from your PC.
   - **Variables** tab → **New repository variable**: name `AZURE_WEBAPP_NAME`, value = the App Service's name
     (e.g. `team-schedule`).
3. Go to the **Actions** tab → **Build, test and deploy to Azure** → **Run workflow** (on `main`).
   It builds the app, runs the tests, and uploads it. After that it runs by itself on every push to `main`.

Until step 5 is done, pushes to `main` still build and test the app; the deploy step is just skipped.

## 6. First visit

Open the site's address. On first start the app creates all its tables in Azure SQL. There are no accounts yet,
so the sign-in page goes straight to **Create supervisor account**: create yours and your group, then add your
employees from the **People** page.

## Taking the site down for maintenance

While you work on something (like the database), you can show everyone a friendly "Back soon" page instead of the
app. In the App Service → **Settings** → **Environment variables**, add:

| Name | Value |
|---|---|
| `Maintenance__Enabled` | `true` |
| `Maintenance__Message` | *(optional)* your own message, e.g. `We're moving to a new database. Back soon!` |
| `Maintenance__Until` | *(optional)* when you expect to be back, e.g. `around 6 PM` (shows as "Back around 6 PM") |

Press **Apply**. The app restarts and every page shows the maintenance page. To end it, delete
`Maintenance__Enabled` (or set it to `false`) and press **Apply**. Anyone still looking at the page is taken back to
the site by themselves within a minute.

- **See it any time:** `/maintenance` on the site shows a preview of the page, even when maintenance is off.
- **If the database can't be reached** when the app starts, it shows the same page by itself (instead of
  crashing) and keeps trying every 30 seconds. The site comes back on its own once the database answers.
- **Health check:** `/health` answers `OK` when the site is working and `503` when it's down. You can point
  App Service → **Health check** at it if you like.

---

## Good to know

- **Backups:** Azure SQL Basic keeps automatic backups and can restore the database to any point in the last
  7 days (SQL database → **Restore**).
- **Logs:** App Service → **Log stream** shows the app's messages live. Errors are also saved under
  `/home/LogFiles/Schedule`.
- **Staying signed in:** App Service keeps the app's sign-in keys in its own storage, so restarts and new
  versions don't sign everyone out.
- **Costs:** set a budget alert (search **Cost Management → Budgets**) a bit under your monthly credit, so you get
  an email before the credit runs out.
- **Turning it off:** deleting the `team-schedule-rg` resource group deletes everything (site and data) and stops
  all charges. That can't be undone.
