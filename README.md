# PayrollManager

A Windows desktop payroll application for a real Illinois employer. The user interface is a
Tauri 2 + React desktop app; all payroll math runs in a tested .NET 10 engine that the frontend
drives as a local JSON-RPC sidecar. Data is stored locally in SQLite.

![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)
![Tauri 2](https://img.shields.io/badge/Tauri-2-24C8DB)
![React 19](https://img.shields.io/badge/React-19-61DAFB)
![SQLite](https://img.shields.io/badge/SQLite-003B57)


> **This is not a demo.** It is intended to pay real people, so correctness leads the roadmap.
> Statutory tax figures are verified against IRS / SSA / Illinois DOR primary sources and cited
> in the code; the engine **throws** rather than guess for any year it has not verified. See
> [Limitations](#limitations--disclaimer) for what it deliberately does *not* do.

---

## Current release — `v0.1.0-preview`

The latest tag builds and publishes **unsigned Windows installers** (see
[Releases](https://github.com/TerminatrX/PayrollTracker/releases)):

- `*_x64-setup.exe` — NSIS installer (simple double-click)
- `*_x64_en-US.msi` — Windows Installer (managed / enterprise installs)

Runs on Windows 10/11 64-bit. **WebView2 installs automatically** if missing. Because the build
is unsigned, SmartScreen will warn on first launch — choose **More info → Run anyway**. All data
stays local (see [Data & storage](#data--storage)).

Installers are produced automatically by the CI workflow (`.github/workflows/release.yml`) when a
`v*` tag is pushed; the release is marked **prerelease**. A manual (`workflow_dispatch`) run builds
the installers to validate the pipeline without publishing.

**What "preview" means:** this is a preview of Illinois payroll calculations. It does not provide a complete compliance solution
— no 941/940/W-2 generation, no e-file, single-state (Illinois) only.

---

## Before your first run after upgrading

- **Confirm each work location.** Migrated employees start with an unconfirmed work state. Enter the resident state and actual work state under Employees. The supported work state is Illinois. Missing or unsupported combinations block posting.
- **Check reciprocal certificates.** For qualifying residents of IA, KY, MI or WI working in Illinois, enter the effective date of the signed IL-W-5-NR. The app exempts Illinois withholding from that pay date. Handle any home-state obligations separately. Other out-of-state profiles and multi-worksite allocations require separate review. See [IDOR Publication 130](https://tax.illinois.gov/research/publications/pubs/who-is-required-to-withhold-illinois-income-tax/withholding-illinois-income-tax-for-my-employees.html).
- **Confirm the IDES year and rate.** One employer rate is active at a time. Switching year clears the entry. Payroll never applies a rate to another year. Missing rates produce a warning and understate employer cost.
- **Check Tax Center before year-end.** Complete payroll coverage is 2026. The 2027 [federal withholding schedules](https://www.irs.gov/pub/irs-prior/p15t--2027.pdf), [Social Security wage base](https://www.ssa.gov/oact/COLA/cbb.html), [retirement limits](https://www.irs.gov/pub/irs-drop/n-26-66.pdf) and [IDES wage base](https://ides.illinois.gov/content/dam/soi/en/web/ides/ides_forms_and_publications/ui-tax-rates-2027.pdf) are loaded. Illinois still lists the [2027 IL-700-T as forthcoming](https://tax.illinois.gov/taxprofessionals/draft-forms/withholding-tax-draft-forms.html) as of December 16, 2026. The app blocks 2027 checks pending a verified software update.
- **Review hours.** Weekly entry assumes one or two complete workweeks aligned to the period. For other periods, enter regular and overtime hours separately. The base overtime multiplier excludes any extra regular-rate adjustment for commissions or bonuses. Review those amounts and partial-period salaries separately. A draft survives navigation in the same window. Closing the window discards it.
- **Check historical records separately.** New statements snapshot employee and company identity at issue. Legacy checks retain their previous fallback. This upgrade never recalculates or repairs old posted amounts.

## Architecture

The frontend renders in WebView2 and never touches the database directly. Every request goes
through one bridge command to the Rust shell, which forwards it to the .NET sidecar over
newline-delimited JSON-RPC. Payroll arithmetic stays entirely in the C# engine.

```
React + TypeScript (apps/desktop)
        │  invoke("backend_command", { method, paramsJson })
        ▼
Rust shell (apps/desktop/src-tauri)
        │  newline-delimited JSON-RPC over stdin/stdout
        ▼
payroll-backend.exe  (services/PayrollManager.Backend)
        │
        └── PayrollManager.Domain → EF Core → SQLite
```

**Security posture:**

- **No shell access from page code.** The sidecar is spawned from Rust with `std::process`, not
  through Tauri's shell plugin. The only bridge is `backend_command`, which forwards a *method
  name* the sidecar either recognises or rejects — page code cannot name an executable, pass
  process arguments, or express SQL.
- **Money is display-only in the frontend.** Amounts arrive as already-computed values and are
  rendered as-is; the app never re-derives or sums money in JavaScript, where float drift would
  disagree with the backend's decimal math.
- **One request in flight at a time.** The Rust client serialises calls behind a mutex, so a
  response line always belongs to the request just sent. A pre-send failure is retried once on a
  fresh process; a *post-send* failure (the command may already have committed) is never silently
  replayed.
- **SSNs are encrypted at rest** with Windows DPAPI and never sent to the frontend; only the last
  four digits are kept in plaintext for masked display.

## Repository layout

```
PayrollManager/
├─ apps/desktop/                    # Tauri 2 + React 19 frontend (the current UI)
│  ├─ src/                          #   React app: features, router, IPC bridge
│  │  └─ features/                  #   employees, pay-runs, pay-stubs, reports, settings, audit
│  ├─ src-tauri/                    #   Rust shell — spawns and talks to the sidecar
│  │  ├─ src/main.rs                #     single backend_command bridge, sidecar path resolution
│  │  └─ src/sidecar.rs             #     JSON-RPC client + restart/retry policy
│  └─ scripts/bundle-sidecar.mjs    #   stages the published sidecar into the bundle
│
├─ services/PayrollManager.Backend/ # .NET sidecar: self-contained payroll-backend.exe
│  ├─ Program.cs                    #   stdio host, DB bootstrap, command registration
│  ├─ Rpc/                          #   StdioHost + CommandDispatcher
│  ├─ Handlers/                     #   employee / pay-run / pay-stub / reporting / settings commands
│  └─ Contracts/, Validation/
│
├─ PayrollManager.Domain/           # The payroll engine (authoritative)
│  ├─ Services/Tax/                 #   Federal (Pub 15-T) + Illinois (IL-700-T) withholding
│  ├─ Services/                     #   PayrollService, employer taxes, FLSA overtime, Money, PDF
│  ├─ Services/Security/            #   DPAPI SSN protector
│  ├─ Models/                       #   Employee, PayRun, PayStub, CompanySettings, AuditLogEntry…
│  ├─ Data/                         #   EF Core DbContext, migrations, DB path/bootstrap
│  └─ Migrations/
│
├─ PayrollManager.Domain.Tests/     # xUnit tests for the engine
├─ services/PayrollManager.Backend.Tests/  # xUnit tests for the sidecar commands
│
└─ (root) PayrollManager.UI + Views/ ViewModels/ …   # Legacy WinUI 3 app — being replaced
```

The WinUI 3 project (`PayrollManager.UI.csproj`, plus the root `Views/`, `ViewModels/`,
`Components/`, etc.) is the original UI. It is being superseded by `apps/desktop` and is kept for
reference; new work targets the Tauri frontend and the shared `PayrollManager.Domain` engine.

## The payroll engine

Payroll calculations live in `PayrollManager.Domain` and are covered by the domain and sidecar test suites.

- **Federal income tax withholding** — IRS **Publication 15-T Percentage Method for Automated
  Payroll Systems (Worksheet 1A)**, with full Form W-4 (2020+) support: filing status, the
  Step 2(c) multiple-jobs checkbox, dependents/other credits, other income, deductions, and
  extra per-period withholding.
- **Illinois income tax withholding** — flat **4.95%** with the per-allowance exemption from
  Form IL-W-4 (Line 1 basic, Line 2 additional, Line 3 extra withholding), per Booklet **IL-700-T**.
- **FICA** — Social Security 6.2% up to the annual wage base ($184,500 for 2026), Medicare 1.45%,
  and Additional Medicare 0.9% above $200,000 (withheld **without regard to filing status**, which
  the employee reconciles on Form 8959).
- **Employer taxes** — FUTA (0.6% net / 6.0% gross on the first $7,000) and **Illinois SUI**,
  with a year-specific statutory wage base and an employer rate entered in Settings.
- **401(k)** — pre-tax deferrals capped at the IRC §402(g) elective-deferral limit, with age-based
  catch-up only after annual pre-tax eligibility confirmation. Check the plan and prior-year
  sponsor wages before enabling it. Roth catch-up contributions are unsupported.
- **FLSA overtime** for hourly employees.
- **Money discipline** — every amount is a `decimal`, rounded to the cent **half away from zero**
  (matching IRS worksheet instructions, not banker's rounding). Each line is rounded as produced,
  and every total is the sum of already-rounded lines — so a stub's totals always match the lines
  printed beneath them.
- **Verified tax data** — individual tax tables are compiled in with
  primary-source citations. Running payroll for a year with no verified figures throws
  `TaxRulesNotAvailableException` instead of reusing another year's numbers.

### Pay-run lifecycle

Pay runs move **Draft → Calculated → Posted**, with **Voided** as the only exit from Posted. A
posted run is immutable — money has been committed, so corrections are made by voiding and issuing
an adjustment run, never by editing history. Posting recomputes the amounts and compares them
against a hash of what the user reviewed, so a run can never post numbers different from the ones
that were approved. Every mutation is written to an audit log.

## Features

- **Employees** — list, search, and detail tabs (overview / compensation / taxes); create and
  edit. Captures federal W-4 and Illinois IL-W-4 fields, residential address (printed on the
  stub), hire/termination dates, and an encrypted SSN (masked to the last four digits).
- **Pay runs** — a new-pay-run wizard, the Draft→Calculated→Posted lifecycle above, void with
  reason, and per-run detail.
- **Pay stubs** — printable / PDF earnings statements (QuestPDF) with current-period and
  year-to-date breakdowns of earnings, taxes, and deductions.
- **Dashboard & reports** — company-wide summaries with CSV export.
- **Settings** — company info, pay periods per year, default hours per period, and employer
  unemployment (SUI / FUTA) configuration.
- **Audit log** — an append-only record of pay-run and data changes.

## Prerequisites

**To run an installer:** Windows 10/11 64-bit. WebView2 installs automatically if missing.

**To build from source:**

- Windows 10/11 64-bit
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Node.js](https://nodejs.org/) 24
- [Rust](https://www.rust-lang.org/tools/install) stable (1.77.2+), with the MSVC toolchain
- WebView2 runtime (preinstalled on current Windows; otherwise installed by the app)

## Getting started (development)

The Rust shell launches the .NET sidecar, so the sidecar must build first. `npm run tauri dev`
handles that for you via the configured `beforeDevCommand`.

```bash
# 1. Clone
git clone https://github.com/TerminatrX/PayrollTracker.git
cd PayrollTracker/apps/desktop

# 2. Install frontend dependencies
npm install

# 3. Run the desktop app (builds the sidecar, starts Vite, launches the Tauri window)
npm run tauri dev
```

If you prefer to build the sidecar explicitly:

```bash
dotnet build services/PayrollManager.Backend/PayrollManager.Backend.csproj
```

### Frontend scripts (`apps/desktop`)

| Command | Purpose |
| --- | --- |
| `npm run tauri dev` | Full desktop app with the sidecar |
| `npm run dev` | Vite dev server only (backend calls will fail — no desktop shell) |
| `npm run typecheck` | `tsc --noEmit` |
| `npm run build` | Typecheck + production frontend bundle |
| `npm run tauri build` | Installable Windows bundle (MSI + NSIS) |

### Building installers locally

```bash
cd apps/desktop
node src-tauri/generate-icon.mjs      # icons/ is generated, not committed
npx tauri icon src-tauri/app-icon.png
npm run tauri build                   # publishes the sidecar, builds the UI, bundles MSI + NSIS
```

Output lands in `apps/desktop/src-tauri/target/release/bundle/{msi,nsis}`.

## Data & storage

The SQLite database lives under the per-user app-data directory — **not** the install directory:

```
%LOCALAPPDATA%\com.payrollmanager.desktop\payroll.db
```

On first run, migrations are applied automatically (with a backup taken beforehand), and a
database left at the old install-directory location is relocated automatically — the original is
left in place rather than moved. SSNs in the database are DPAPI-encrypted; only the last four
digits are stored in plaintext.

### Backup and recovery

On Windows the desktop service uses current-user DPAPI for new manual, pre-migration, daily
and pre-payroll backups. The daily snapshot runs on startup and before posting, once per UTC day
when the application is used. Keep the originating Windows profile and computer available.
These copies alone cannot support disaster recovery after losing the Windows profile.
Company Settings → Recover copy writes a separate **unencrypted** SQLite file to a unique
Recovery directory and validates its integrity. It leaves the active database untouched.
Protect recovered files, older unencrypted backups and the live database. No backups are
automatically pruned. For profile-independent recovery maintain a separate secure backup plan.

## Configuration

Configured on the **Settings** page:

- **Company** — name, address, Tax ID
- **Pay periods** — periods per year (default 26, bi-weekly) and default hours per period
  (default 80 for hourly employees)
- **Employer unemployment** — Illinois SUI rate and year (from the IDES rate notice) and
  whether the full FUTA credit applies. These are employer-specific and must be entered.

Statutory federal and Illinois withholding figures are **not** user-editable — they are law, keyed
to the year of the pay date, and maintained in code with source citations.

## Testing

```bash
dotnet test PayrollManager.Domain.Tests
dotnet test services/PayrollManager.Backend.Tests
```

Coverage spans the withholding calculators (federal Pub 15-T and Illinois), employer taxes, FLSA
overtime, pay-period math, aggregation/reporting, CSV export, pay-stub statements and persistence,
database bootstrap/migrations, and the sidecar JSON-RPC command handlers.

## Technology stack

| Layer | Technology |
| --- | --- |
| Desktop shell | Tauri 2 (Rust), WebView2 |
| Frontend | React 19, TypeScript, Vite, Tailwind CSS v4, TanStack React Query, React Router, react-hook-form + Zod |
| Sidecar | .NET 10 self-contained single-file executable, newline-delimited JSON-RPC over stdio |
| Engine | .NET 10, Entity Framework Core 10, SQLite, QuestPDF (pay stubs), DPAPI (SSN encryption) |
| Legacy UI | WinUI 3 (Windows App SDK) — being replaced |

## Limitations & disclaimer

This is preview software for a single Illinois employer. It computes withholding and net pay; it
does **not**:

- generate or file employment-tax forms (941, 940, W-2) or handle deposits/e-file,
- support states other than Illinois or multi-state employees,
- provide signed installers (SmartScreen will warn — this is expected).

It is not tax or legal advice. The employer remains responsible for deposit and filing
obligations. Verify results before relying on them to pay people.

## License

No open-source license is granted. This is a private project; all rights reserved unless a
`LICENSE` file is added to the repository.
