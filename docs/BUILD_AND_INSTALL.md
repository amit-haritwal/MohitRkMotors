# Build & Windows Installer Guide

## Target OS Compatibility
- **Supported Windows Versions:** Windows 7 SP1 (32-bit and 64-bit), Windows 8.1, Windows 10, Windows 11.
- **Runtime:** .NET Framework 4.8 (pre-installed on Windows 10/11; on Windows 7 SP1, install Microsoft's official offline `ndp48-x86-x64-allos-enu.exe` once if not already present).

## Option A — Build via AppVeyor (Free Windows Cloud Build, Zero Installs on Windows PC)
1. Push this folder to a private GitHub, GitLab, or Bitbucket repository.
2. Sign in to [AppVeyor](https://www.appveyor.com/) and click **New Project** → select your repository (it automatically detects `appveyor.yml`).
3. Wait ~2–3 minutes for AppVeyor's `Visual Studio 2022` worker to compile, test, and package the installer.
4. Click the **Artifacts** tab in AppVeyor and download **`MohitRkMotors-Setup-1.0.0.exe`**.

## Option B — Build via GitHub Actions
1. Push this folder to GitHub.
2. Open the **Actions** tab and run **Build Windows 7-11 Installer** (`.github/workflows/build-windows.yml`).
3. Download **`MohitRkMotors-Windows-Installer`** (`MohitRkMotors-Setup-1.0.0.exe`) from the workflow artifacts.

## Option C — Build Locally on a Windows PC
Prerequisites on Windows:
- Visual Studio 2022 (or Build Tools for Visual Studio) with **.NET Framework 4.8 targeting pack**
- **Inno Setup 6** (`https://jrsoftware.org/isinfo.php`)

Commands in **Developer Command Prompt for VS 2022**:
```bat
msbuild MohitRkMotors.Billing.sln /t:Restore /p:Configuration=Release
msbuild MohitRkMotors.Billing.sln /p:Configuration=Release /p:Platform="Any CPU"
dotnet test tests\MohitRkMotors.Billing.Tests\MohitRkMotors.Billing.Tests.csproj -c Release --no-build
"C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\MohitRkMotors.iss
```
Output installer: `installer\output\MohitRkMotors-Setup-1.0.0.exe`.

## Data Safety Across Upgrades
- Program files install under `C:\Program Files\MohitRkMotorsBilling\`.
- Your SQLite database (`billing.db`), backups, and logs live in `%LocalAppData%\MohitRkMotors\`.
- Installing a newer `MohitRkMotors-Setup-x.y.z.exe` updates the application while preserving all existing invoices, items, customers, and settings.
