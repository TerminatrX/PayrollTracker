using PayrollManager.Domain.Models;

namespace PayrollManager.Domain.Services.Tax;

/// <summary>Single Illinois worksite. See IDOR Pub 130 and Form IL-W-5-NR.</summary>
public static class StateWithholding
{
    public static bool Reciprocal(string? state) =>
        state?.Trim().ToUpperInvariant() is "IA" or "KY" or "MI" or "WI";

    public static string? Blocker(Employee employee, DateTime payDate)
    {
        var home = employee.State?.Trim().ToUpperInvariant();
        if (!string.Equals(employee.WorkState, "IL", StringComparison.OrdinalIgnoreCase))
            return "Confirm an Illinois work location. Payroll for other work states is unavailable.";
        if (string.IsNullOrEmpty(home)) return "Enter the employee’s resident state.";
        if (home != "IL" && !Reciprocal(home))
            return $"The {home} residence / IL work combination requires an unsupported state review.";
        if (employee.IlReciprocityFrom.HasValue && !Reciprocal(home))
            return "Remove the IL-W-5-NR election or correct the resident state.";
        if (home != "IL" && !IsExempt(employee, payDate))
            return $"Review {home} withholding and the effective IL-W-5-NR before posting. Only certified reciprocity is supported.";
        if (IsExempt(employee, payDate) && employee.IlExtraWithholding != 0)
            return "Resolve the conflicting Illinois exemption and extra withholding.";
        return null;
    }

    public static bool IsExempt(Employee employee, DateTime payDate) =>
        Reciprocal(employee.State) && employee.IlReciprocityFrom?.Date <= payDate.Date;

    public static TaxLine Calculate(Employee employee, DateTime payDate, decimal wages, int periods)
    {
        if (Blocker(employee, payDate) is { } problem)
            throw new PayRunPostingException($"{employee.FullName}: {problem}");

        var rules = IllinoisWithholdingCalculator.GetRules(payDate.Year);
        if (IsExempt(employee, payDate))
            return new TaxLine { Type = TaxType.StateIncome, Description = "IL exempt (IL-W-5-NR)" };

        var form = new IllinoisW4Info(employee.IlBasicAllowances, employee.IlAdditionalAllowances,
            employee.IlExtraWithholding);
        return new TaxLine
        {
            Type = TaxType.StateIncome,
            Amount = IllinoisWithholdingCalculator.Calculate(wages, periods, form, payDate.Year),
            Rate = rules.Rate * 100m,
            TaxableAmount = wages,
            Description = $"IL Income Tax ({rules.Rate * 100m:0.##}%)"
        };
    }
}
