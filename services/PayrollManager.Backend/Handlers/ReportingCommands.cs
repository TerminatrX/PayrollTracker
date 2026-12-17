using Microsoft.EntityFrameworkCore;
using PayrollManager.Backend.Contracts;
using PayrollManager.Backend.Rpc;
using PayrollManager.Domain.Data;
using PayrollManager.Domain.Models;
using PayrollManager.Domain.Services;

namespace PayrollManager.Backend.Handlers;

/// <summary>
/// Read-only reporting: dashboard KPIs, the payroll register report (with CSV export), and the
/// audit log. All totals count only POSTED runs (AggregationService enforces this).
/// </summary>
public sealed class ReportingCommands
{
    private readonly Func<AppDbContext> _contextFactory;

    private readonly Func<DateTime> _today;

    public ReportingCommands(Func<AppDbContext> contextFactory, Func<DateTime>? today = null)
    {
        _contextFactory = contextFactory;
        _today = today ?? (() => DateTime.Today);
    }

    public void RegisterOn(CommandDispatcher dispatcher)
    {
        dispatcher.Register("get_dashboard", (_, ct) => GetDashboardAsync(ct));
        dispatcher.Register("get_payroll_report", (p, ct) => GetReportAsync(p, ct));
        dispatcher.Register("export_payroll_report", (p, ct) => ExportReportAsync(p, ct));
        dispatcher.Register("get_audit_log", (p, ct) => GetAuditLogAsync(p, ct));
    }

    private async Task<object?> GetDashboardAsync(CancellationToken ct)
    {
        await using var db = _contextFactory();
        var aggregation = new AggregationService(db);
        var settingsService = new CompanySettingsService(db);

        var today = _today();
        var year = today.Year;
        var companyYtd = await aggregation.GetCompanyYtdTotalsAsync(year);
        var employerYtd = await SumEmployerTaxesAsync(db, new DateTime(year, 1, 1), new DateTime(year, 12, 31), ct);

        var active = await db.Employees.AsNoTracking().Where(e => e.IsActive).ToListAsync(ct);
        var startMonth = new DateTime(year, today.Month, 1).AddMonths(-11);
        var endMonth = startMonth.AddMonths(12);
        var history = await db.PayStubs.AsNoTracking()
            .Where(s => s.PayRun!.Status == PayRunStatus.Posted && s.PayRun.PayDate >= startMonth &&
                        s.PayRun.PayDate < endMonth)
            .Select(s => new { s.PayRun!.PayDate, s.GrossPay, s.NetPay }).ToListAsync(ct);
        var months = history.ToLookup(s => new DateTime(s.PayDate.Year, s.PayDate.Month, 1));

        var postedRuns = await db.PayRuns.AsNoTracking()
            .Where(r => r.Status == PayRunStatus.Posted)
            .OrderByDescending(r => r.PayDate).ThenByDescending(r => r.Id)
            .ToListAsync(ct);

        var lastRun = postedRuns.FirstOrDefault();

        // Next pay date, projected from the last non-voided run and the company frequency.
        var settings = await settingsService.GetSettingsAsync();
        var frequency = PayPeriodCalculator.GetPayFrequency(settings.PayPeriodsPerYear);
        var lastNonVoided = await db.PayRuns.AsNoTracking()
            .Where(r => r.Status != PayRunStatus.Voided)
            .OrderByDescending(r => r.PayDate).ThenByDescending(r => r.Id)
            .FirstOrDefaultAsync(ct);
        var nextPayDate = PayPeriodCalculator.CalculateNextPeriod(lastNonVoided, frequency).PayDate;

        return new DashboardDto
        {
            Year = year,
            CompanyYtd = CompanyTotalsDto.From(companyYtd, employerYtd.Total),
            ActiveEmployeeCount = active.Count,
            MissingForms = active.Count(e => !e.W4OnFile),
            IncompleteProfiles = active.Count(e => Domain.Services.Tax.StateWithholding.Blocker(e, nextPayDate) != null),
            Trend = Enumerable.Range(0, 12).Select(i => startMonth.AddMonths(i))
                .Select(month => new MonthlyPayroll(month, months[month].Sum(x => x.GrossPay),
                    months[month].Sum(x => x.NetPay))).ToArray(),
            PostedRunCount = postedRuns.Count,
            LastPayRun = lastRun is null ? null : await BuildRunSummaryAsync(db, lastRun, ct),
            NextPayDate = nextPayDate,
            SuiConfigured = settings.SuiRatePercent > 0m && settings.SuiRateYear == year
        };
    }

    private async Task<object?> GetReportAsync(System.Text.Json.JsonElement? parameters, CancellationToken ct)
    {
        var request = CommandDispatcher.RequireParams<PayrollReportRequest>(parameters);
        ValidateRange(request.StartDate, request.EndDate);

        await using var db = _contextFactory();
        var aggregation = new AggregationService(db);

        var employees = await aggregation.GetAllEmployeeTotalsAsync(request.StartDate, request.EndDate);
        var company = BuildCompanyTotals(employees);
        var employerTaxes = await SumEmployerTaxesAsync(db, request.StartDate, request.EndDate, ct);

        return new PayrollReportDto
        {
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            Company = CompanyTotalsDto.From(company, employerTaxes.Total),
            Liabilities = employerTaxes,
            Employees = employees.Select(EmployeeTotalsDto.From).ToList()
        };
    }

    private async Task<object?> ExportReportAsync(System.Text.Json.JsonElement? parameters, CancellationToken ct)
    {
        var request = CommandDispatcher.RequireParams<ExportPayrollReportRequest>(parameters);
        ValidateRange(request.StartDate, request.EndDate);

        if (string.IsNullOrWhiteSpace(request.OutputPath))
        {
            throw RpcException.Validation(new Dictionary<string, string[]>
            {
                ["outputPath"] = new[] { "A destination path is required." }
            });
        }

        await using var db = _contextFactory();
        var aggregation = new AggregationService(db);
        var settingsService = new CompanySettingsService(db);
        var exportService = new ExportService(db, settingsService);

        var employees = await aggregation.GetAllEmployeeTotalsAsync(request.StartDate, request.EndDate);
        var company = BuildCompanyTotals(employees);

        var employer = await SumEmployerTaxesAsync(db, request.StartDate, request.EndDate, ct);
        company.EmployerSocialSecurity = employer.SocialSecurity;
        company.EmployerMedicare = employer.Medicare;
        company.EmployerFuta = employer.Futa;
        company.EmployerSui = employer.Sui;

        var path = await exportService.ExportReportToCsvAsync(
            employees, company, request.StartDate, request.EndDate, request.OutputPath);

        return new ExportReportResponse { Path = path };
    }

    private async Task<object?> GetAuditLogAsync(System.Text.Json.JsonElement? parameters, CancellationToken ct)
    {
        var request = CommandDispatcher.ParamsOrDefault<GetAuditLogRequest>(parameters);
        var limit = Math.Clamp(request.Limit <= 0 ? 200 : request.Limit, 1, 1000);

        await using var db = _contextFactory();

        var entries = await db.AuditLog
            .AsNoTracking()
            .OrderByDescending(a => a.TimestampUtc)
            .ThenByDescending(a => a.Id)
            .Take(limit)
            .ToListAsync(ct);

        return new GetAuditLogResponse { Entries = entries.Select(AuditEntryDto.From).ToList() };
    }

    /// <summary>
    /// Sums employer-paid taxes for POSTED runs whose pay date is in the range. CompanyTotals
    /// predates employer taxes, so this is computed separately (client-side, as SQLite cannot
    /// SUM decimals server-side).
    /// </summary>
    private static async Task<EmployerLiabilities> SumEmployerTaxesAsync(AppDbContext db, DateTime start, DateTime end, CancellationToken ct)
    {
        var stubs = await db.PayStubs
            .AsNoTracking()
            .Where(s => s.PayRun!.Status == PayRunStatus.Posted &&
                        s.PayRun.PayDate >= start && s.PayRun.PayDate <= end)
            .ToListAsync(ct);

        return new(stubs.Sum(s => s.EmployerSocialSecurity), stubs.Sum(s => s.EmployerMedicare),
            stubs.Sum(s => s.EmployerFuta), stubs.Sum(s => s.EmployerSui));
    }

    /// <summary>Rolls per-employee totals up into a company total.</summary>
    private static CompanyTotals BuildCompanyTotals(IReadOnlyList<EmployeeTotals> employees) => new()
    {
        EmployeeCount = employees.Count,
        PayStubCount = employees.Sum(e => e.PayStubCount),
        GrossPay = employees.Sum(e => e.GrossPay),
        FederalTax = employees.Sum(e => e.FederalTax),
        StateTax = employees.Sum(e => e.StateTax),
        SocialSecurity = employees.Sum(e => e.SocialSecurity),
        Medicare = employees.Sum(e => e.Medicare),
        TotalTaxes = employees.Sum(e => e.TotalTaxes),
        PreTax401k = employees.Sum(e => e.PreTax401k),
        PostTaxDeductions = employees.Sum(e => e.PostTaxDeductions),
        TotalDeductions = employees.Sum(e => e.TotalDeductions),
        NetPay = employees.Sum(e => e.NetPay)
    };

    private async Task<PayRunSummaryDto> BuildRunSummaryAsync(AppDbContext db, PayRun run, CancellationToken ct)
    {
        var stubs = await db.PayStubs.AsNoTracking().Where(s => s.PayRunId == run.Id).ToListAsync(ct);
        var gross = stubs.Sum(s => s.GrossPay);
        var employerTaxes = stubs.Sum(s => s.TotalEmployerTaxes);

        return new PayRunSummaryDto
        {
            Id = run.Id,
            PeriodStart = run.PeriodStart,
            PeriodEnd = run.PeriodEnd,
            PayDate = run.PayDate,
            Status = run.Status.ToString(),
            EmployeeCount = stubs.Count,
            GrossPay = gross,
            NetPay = stubs.Sum(s => s.NetPay),
            EmployeeTaxes = stubs.Sum(s => s.TotalTaxes),
            EmployerTaxes = employerTaxes,
            TotalEmployerCost = gross + employerTaxes,
            PostedAtUtc = run.PostedAtUtc,
            VoidedAtUtc = run.VoidedAtUtc,
            VoidReason = run.VoidReason,
            EngineVersion = run.CalculationEngineVersion
        };
    }

    private static void ValidateRange(DateTime start, DateTime end)
    {
        if (end < start)
        {
            throw RpcException.Validation(new Dictionary<string, string[]>
            {
                ["endDate"] = new[] { "End date cannot precede the start date." }
            });
        }
    }
}
