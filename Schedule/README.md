# Schedule Project

## Purpose
Add information about the purpose of this project

## Key Campus Contacts
Contact information for key campus employees associated with this project

| Name               | Email                       | Phone                  | Notes                              |
|--------------------|-----------------------------|------------------------|------------------------------------|
|                    |                             |                        |                                    |

## 3rd Party Vendor Support (REMOVE THIS SECTION IF IT DOES NOT APPLY) ##
Vendor name and contact information for vendor support if needed

| Name               | Email                       | Phone                  | Notes                              |
|--------------------|-----------------------------|------------------------|------------------------------------|
|                    |                             |                        |                                    |

### 3rd Party Vendor Application Documentation (IF AVAILABLE)

| Document                           | Network Location                                                   |
|------------------------------------|--------------------------------------------------------------------|
|                                    |                                                                    |


## Blazor Web App Project
Important info about web application

## Console Project
Important info about batch program

### Background
Background information about the purpose of the project, why it is needed, and who the target audience is.

## Deployment Details
Include information about how this application is to be deployed for dev and prod. 

Include information about the Azure DevOps Buils/Release pipeline if configured.
- Triggers for automated build/release
- Key branches (should be `main` and `dev`, but include any others as well)

| Project | Environment | Server    | Directory                                |
|---------|-------------|-----------|------------------------------------------|
| Console | Dev         | CronStage | `\\cronstage\c$\ByuiProcesses\Schedule` |
| Console | Prod        | Cron      | `\\cron2019\c$\ByuiProcesses\Schedule`  |
| Blazor  | Dev         | Isaac     | `\\isaac\wwwroot$\Schedule`             |
| Blazor  | Prod        | Jacobs    | Jacob1-5 `\\jacob1\wwwroot$\Schedule`   |
