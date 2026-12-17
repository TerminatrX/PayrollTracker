import { createBrowserRouter, Navigate } from "react-router-dom";

import { AppShell } from "@/components/layout/AppShell";
import { EmptyState } from "@/components/ui/primitives";
import { EmployeesPage } from "@/features/employees/EmployeesPage";
import { TaxCenter } from "@/features/settings/TaxCenter";
import { PayRunsPage } from "@/features/pay-runs/PayRunsPage";
import { PayRunDetail } from "@/features/pay-runs/PayRunDetail";
import { DashboardPage } from "@/features/dashboard/DashboardPage";
import { AuditLogPage } from "@/features/audit/AuditLogPage";
import { PayStubPage } from "@/features/pay-stubs/PayStubPage";
import {
  EmployeeCompensationTab,
  EmployeeOverviewTab,
  EmployeeTaxesTab,
} from "@/features/employees/EmployeeDetail";
import {
  EmployeeCreateRoute,
  EmployeeDetailRoute,
  EmployeeEditRoute,
} from "@/features/employees/routes";

export const router = createBrowserRouter([
  {
    path: "/",
    element: <AppShell />,
    children: [
      { index: true, element: <Navigate to="/dashboard" replace /> },
      { path: "dashboard", element: <DashboardPage /> },
      {
        path: "employees",
        element: <EmployeesPage />,
        children: [
          { path: "new", element: <EmployeeCreateRoute /> },
          { path: ":employeeId/edit", element: <EmployeeEditRoute /> },
          {
            path: ":employeeId",
            element: <EmployeeDetailRoute />,
            children: [
              { index: true, element: <EmployeeOverviewTab /> },
              { path: "compensation", element: <EmployeeCompensationTab /> },
              { path: "taxes", element: <EmployeeTaxesTab /> },
            ],
          },
        ],
      },
      {
        path: "pay-runs",
        children: [
          { index: true, element: <PayRunsPage /> },
          { path: "new", lazy: async () => ({ Component: (await import("@/features/pay-runs/NewPayRunWizard")).NewPayRunWizard }) },
          { path: ":payRunId", element: <PayRunDetail /> },
        ],
      },
      { path: "pay-stubs/:payStubId", element: <PayStubPage /> },
      { path: "reports", lazy: async () => ({ Component: (await import("@/features/reports/ReportsPage")).ReportsPage }) },
      { path: "tax-center", element: <TaxCenter /> },
      { path: "settings", lazy: async () => ({ Component: (await import("@/features/settings/SettingsPage")).SettingsPage }) },
      { path: "audit", element: <AuditLogPage /> },
      {
        path: "*",
        element: (
          <EmptyState
            title="Not built yet"
            description="This area is part of a later milestone. Employees is the completed vertical slice."
          />
        ),
      },
    ],
  },
]);
