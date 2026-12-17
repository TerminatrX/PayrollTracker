import { useTaxCenter } from "../settings/TaxCenter";
import { Link, useNavigate } from "react-router-dom";
import { useQuery } from "@tanstack/react-query";

import { callBackend } from "@/lib/ipc";
import { Button, Card, EmptyState, StatCard, cx } from "@/components/ui/primitives";
import { formatCurrency, formatDate } from "@/lib/format";
import type { DashboardData } from "@/types/api";

export function DashboardPage() {
  const navigate = useNavigate();
  const { data, isPending, isError, error, refetch } = useQuery({
    queryKey: ["dashboard"],
    queryFn: () => callBackend<DashboardData>("get_dashboard"),
  });

  return (
    <div className="flex min-h-0 flex-1 flex-col">
      <header className="flex shrink-0 items-start justify-between border-b border-outline-variant px-6 py-4">
        <div className="flex flex-col gap-1">
          <h1 className="text-[24px] font-semibold leading-8 tracking-[-0.02em] text-white">Dashboard</h1>
          <p className="text-[13px] text-on-surface-variant">
            {data ? `Year-to-date, ${data.year}` : "Payroll at a glance"}
          </p>
        </div>
        <Button variant="primary" onClick={() => navigate("/pay-runs/new")}>Run Payroll</Button>
      </header>

      <div className="min-h-0 flex-1 overflow-y-auto px-6 py-5">
        {isPending && <EmptyState title="Loading dashboard…" />}

        {isError && (
          <EmptyState
            title="Could not load the dashboard"
            description={error instanceof Error ? error.message : undefined}
            action={<Button size="sm" onClick={() => void refetch()}>Retry</Button>}
          />
        )}

        {data && <DashboardBody data={data} onOpenRun={(id) => navigate(`/pay-runs/${id}`)} />}
      </div>
    </div>
  );
}

function DashboardBody({ data, onOpenRun }: { data: DashboardData; onOpenRun: (id: number) => void }) {
  const ytd = data.companyYtd;
  const { data: years } = useTaxCenter();
  const nextYear = Number(data.nextPayDate?.slice(0, 4)) || data.year;
  const missing = years && !years.find(y => y.year === nextYear)?.illinois;
  const today = new Date();
  const remaining = Math.ceil((new Date(today.getFullYear() + 1, 0, 1).getTime() - today.getTime()) / 86400000);
  const nextTablesMissing = years && !years.find(y => y.year === today.getFullYear() + 1)?.illinois;
  const peak = Math.max(1, ...data.trend.map(p => p.gross));

  return (
    <div className="flex flex-col gap-5">
      {!missing && remaining <= 60 && nextTablesMissing && (
        <Link to="/tax-center" className={cx("rounded-lg border px-4 py-3 text-sm",
          remaining <= 15 ? "border-error/30 bg-error/10 text-error" :
          remaining <= 30 ? "border-tertiary/30 bg-tertiary/10 text-tertiary" :
          "border-primary/30 bg-primary/10 text-primary")}>
          Next year starts in {remaining} {remaining === 1 ? "day" : "days"}. Illinois withholding tables still need an update →
        </Link>
      )}
      {missing && <Link className="rounded-lg border border-error/40 bg-error/10 px-4 py-3 text-sm text-error" to="/tax-center">
        The next pay date requires {nextYear} tax tables. Review missing rules →
      </Link>}
      {!data.suiConfigured && (
        <div role="alert" className="rounded-lg border border-tertiary/40 bg-tertiary/10 px-4 py-3 text-[13px] text-tertiary">
          State unemployment (SUI) is not configured, so employer cost below is understated.{" "}
          <Link to="/settings" className="underline">Configure it in Company Settings.</Link>
        </div>
      )}

      {/* Primary KPIs */}
      <div className="grid grid-cols-4 gap-4">
        <StatCard label="YTD Gross Payroll" value={formatCurrency(ytd.grossPay)} caption={`${ytd.payStubCount} pay stub${ytd.payStubCount === 1 ? "" : "s"}`} />
        <StatCard label="YTD Net Paid" value={formatCurrency(ytd.netPay)} tone="positive" />
        <StatCard label="YTD Employer Cost" value={formatCurrency(ytd.totalEmployerCost)} caption="Gross + employer taxes" />
        <StatCard label="Active Employees" value={String(data.activeEmployeeCount)} caption={`${data.postedRunCount} posted run${data.postedRunCount === 1 ? "" : "s"}`} />
      </div>

      {/* Next run + last run */}
      <div className="grid grid-cols-2 gap-4">
        <Card className="flex flex-col gap-3 p-5">
          <span className="text-[11px] font-bold uppercase tracking-[0.05em] text-on-surface-variant">Next Scheduled Pay Date</span>
          <span className="tabular text-[24px] font-semibold leading-8 tracking-[-0.02em] text-white">
            {data.nextPayDate ? formatDate(data.nextPayDate) : "—"}
          </span>
          <span className="text-[12px] text-on-surface-variant/70">Projected from your pay frequency and last run.</span>
        </Card>

        <Card className="flex flex-col gap-3 p-5">
          <span className="text-[11px] font-bold uppercase tracking-[0.05em] text-on-surface-variant">Last Pay Run</span>
          {data.lastPayRun ? (
            <button
              type="button"
              onClick={() => onOpenRun(data.lastPayRun!.id)}
              className="flex flex-col gap-1 text-left"
            >
              <span className="tabular text-[24px] font-semibold leading-8 tracking-[-0.02em] text-primary">
                {formatCurrency(data.lastPayRun.netPay)}
              </span>
              <span className="text-[12px] text-on-surface-variant/70">
                Paid {formatDate(data.lastPayRun.payDate)} · {data.lastPayRun.employeeCount} employee{data.lastPayRun.employeeCount === 1 ? "" : "s"} · view →
              </span>
            </button>
          ) : (
            <span className="text-[13px] text-on-surface-variant">No pay runs yet.</span>
          )}
        </Card>
      </div>

      <div className="grid grid-cols-[1.8fr_1fr] gap-4">
        <Card className="min-w-0 p-5">
          <div className="flex items-center justify-between">
            <h2 className="font-semibold">Payroll over 12 months</h2>
            <div className="flex gap-3 text-xs"><span className="text-primary">● Gross</span><span className="text-secondary">● Net</span></div>
          </div>
          <div className="mt-4 flex h-32 gap-2">
            {data.trend.map(p => {
              const label = formatDate(p.month).slice(0, 3);
              const detail = p.month.slice(0, 7) + " · Gross " + formatCurrency(p.gross) + " · Net " + formatCurrency(p.net);
              return <div className="group relative flex min-w-0 flex-1 flex-col items-center" key={p.month} tabIndex={0} aria-label={detail}>
                <div className="absolute bottom-full z-10 hidden rounded bg-surface-high px-2 py-1 text-xs whitespace-nowrap shadow-lg group-hover:block group-focus:block">{detail}</div>
                <div className="flex w-full flex-1 items-end justify-center gap-0.5 border-b border-outline-variant bg-surface-high/30">
                  <span className="w-1/3 rounded-t-sm bg-primary" style={{height: (100 * p.gross / peak) + "%"}} />
                  <span className="w-1/3 rounded-t-sm bg-secondary" style={{height: (100 * p.net / peak) + "%"}} />
                </div>
                <span className="mt-2 text-[11px] text-on-surface-variant">{label}</span>
              </div>;
            })}
          </div>
        </Card>
        <Card className="flex flex-col gap-3 p-5">
          <h2 className="font-semibold">Before the next run</h2>
          <Link to="/employees" className="flex justify-between text-sm hover:underline">Missing W-4s <strong>{data.missingForms}</strong></Link>
          <Link to="/employees" className="flex justify-between text-sm hover:underline">State profiles to review <strong>{data.incompleteProfiles}</strong></Link>
          <Link to="/tax-center" className="mt-auto border-t border-outline-variant pt-3 text-sm text-primary hover:underline">Review tax tables →</Link>
        </Card>
      </div>

      {/* YTD tax breakdown */}
      <Card className="flex flex-col gap-4 p-5">
        <h3 className="text-[11px] font-bold uppercase tracking-[0.05em] text-on-surface-variant">
          Year-to-Date Withholding & Contributions
        </h3>
        <div className="grid grid-cols-3 gap-x-8 gap-y-4 sm:grid-cols-4">
          <Metric label="Federal Income Tax" value={ytd.federalTax} />
          <Metric label="Illinois Income Tax" value={ytd.stateTax} />
          <Metric label="Social Security" value={ytd.socialSecurity} />
          <Metric label="Medicare" value={ytd.medicare} />
          <Metric label="401(k) Pre-Tax" value={ytd.preTax401k} />
          <Metric label="Post-Tax Deductions" value={ytd.postTaxDeductions} />
          <Metric label="Total Withheld" value={ytd.totalTaxes} />
          <Metric label="Employer Taxes" value={ytd.employerTaxes} />
        </div>
      </Card>
    </div>
  );
}

function Metric({ label, value }: { label: string; value: number }) {
  return (
    <div className="flex flex-col gap-1">
      <span className="text-[11px] font-bold uppercase tracking-[0.05em] text-on-surface-variant/70">{label}</span>
      <span className={cx("tabular text-[15px] font-medium text-on-surface")}>{formatCurrency(value)}</span>
    </div>
  );
}
