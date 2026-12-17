import { useState } from "react";
import { Link } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";
import { Card, EmptyState, Select, cx } from "@/components/ui/primitives";
import { formatCurrency, formatPercent } from "@/lib/format";
import { callBackend } from "@/lib/ipc";

interface TaxYear {
  year: number;
  engine: string;
  federal: {
    socialSecurityWageBase: number;
    electiveDeferralLimit: number;
    catchUpContributionLimit: number;
    enhancedCatchUpLimit: number;
    futaWageBase: number;
  };
  illinois?: { basicAllowanceAmount: number; additionalAllowanceAmount: number } | null;
  wageBase: number;
  ratePercent: number;
}

export function useTaxCenter() {
  return useQuery({
    queryKey: ["tax-center"],
    queryFn: () => callBackend<TaxYear[]>("get_tax_center"),
  });
}

export function TaxCenter() {
  const { data, isPending, error } = useTaxCenter();
  const [year, setYear] = useState(new Date().getFullYear());
  if (isPending) return <EmptyState title="Checking tax tables…" />;
  if (!data?.length) return <EmptyState title="Tax tables unavailable" description={error?.message} />;
  const record = data.find((item) => item.year === year) ?? data[data.length - 1]!;
  const { federal, illinois, ratePercent, wageBase } = record;
  const money = formatCurrency;
  const checks = [
    ["Federal income tax", "IRS Publication 15-T · Worksheet 1A", "Loaded"],
    ["Social Security", money(federal.socialSecurityWageBase) + " annual wage base", "Loaded"],
    ["401(k) deferrals", money(federal.electiveDeferralLimit) + " standard limit", "Loaded"],
    ["Catch-up contributions", money(federal.catchUpContributionLimit) + " age 50+ · " + money(federal.enhancedCatchUpLimit) + " ages 60–63", "Plan approval"],
    ["Federal unemployment", money(federal.futaWageBase) + " annual wage base", "Loaded"],
    ["Illinois income tax", illinois ? money(illinois.basicAllowanceAmount) + " basic · " + money(illinois.additionalAllowanceAmount) + " additional" : "IL-700-T update required before posting", illinois ? "Loaded" : "Blocked"],
    ["Illinois unemployment", money(wageBase) + " annual wage base", ratePercent ? formatPercent(ratePercent) : "Rate missing"],
  ] as const;
  return (
    <div className="min-h-0 flex-1 overflow-y-auto">
      <header className="flex items-center justify-between border-b border-outline-variant px-6 py-4">
        <div><h1 className="text-2xl font-semibold text-white">Tax Center</h1>
          <p className="mt-1 text-sm text-on-surface-variant">Rules apply to the year of the pay date.</p></div>
        <div className="w-40"><Select aria-label="Tax year" value={record.year} onChange={e => setYear(Number(e.target.value))}>
          {data.map(item => <option key={item.year} value={item.year}>Tax year {item.year}</option>)}
        </Select></div>
      </header>
      <div className="mx-auto flex max-w-5xl flex-col gap-5 p-6">
        <Card className="overflow-hidden">
          <div className="flex items-center justify-between bg-surface-lowest px-5 py-4">
            <h2 className="font-semibold">Payroll rules · {record.year}</h2>
            <span className="text-xs text-on-surface-variant">Engine {record.engine}</span>
          </div>
          {checks.map(([title, detail, status]) => (
            <div key={title} className="grid grid-cols-[1fr_1.8fr_auto] items-center gap-4 border-t border-outline-variant/50 px-5 py-4">
              <span className="font-medium">{title}</span>
              <span className="tabular text-[13px] text-on-surface-variant">{detail}</span>
              <span className={cx("rounded-full px-3 py-1 text-xs font-medium",
                status === "Blocked" ? "bg-error/10 text-error" :
                status === "Rate missing" || status === "Plan approval" ? "bg-tertiary/10 text-tertiary" :
                "bg-secondary/10 text-secondary")}>{status}</span>
            </div>
          ))}
        </Card>
        <div className="grid grid-cols-2 gap-4">
          <Card className="p-5"><h2 className="font-semibold">Employer rates</h2>
            <p className="my-2 text-[13px] text-on-surface-variant">Enter the year and contribution rate from the IDES notice. The wage base is automatic.</p>
            <Link className="text-primary hover:underline" to="/settings">Review company settings →</Link></Card>
          <Card className="p-5"><h2 className="font-semibold">Employee certificates</h2>
            <p className="my-2 text-[13px] text-on-surface-variant">Review home and work states, IL-W-4 adjustments and signed reciprocal exemptions.</p>
            <Link className="text-primary hover:underline" to="/employees">Review employees →</Link></Card>
        </div>
      </div>
    </div>
  );
}
