import { Routes } from '@angular/router';
import { authGuard, roleGuard } from './core/auth.guard';

export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./pages/login.page').then((m) => m.LoginPage) },
  {
    path: '',
    loadComponent: () => import('./layout/shell.component').then((m) => m.ShellComponent),
    canActivate: [authGuard],
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      { path: 'dashboard', loadComponent: () => import('./pages/dashboard.page').then((m) => m.DashboardPage) },
      { path: 'patients', loadComponent: () => import('./pages/patients.page').then((m) => m.PatientsPage) },
      {
        path: 'patients/:patientId',
        loadComponent: () => import('./pages/patient-detail.page').then((m) => m.PatientDetailPage)
      },
      { path: 'appointments', loadComponent: () => import('./pages/appointments.page').then((m) => m.AppointmentsPage) },
      {
        path: 'appointments/:appointmentId/encounter',
        loadComponent: () => import('./pages/encounter.page').then((m) => m.EncounterPage),
        canActivate: [roleGuard(['Doctor', 'Nurse'])]
      },
      { path: 'invoices', loadComponent: () => import('./pages/invoices.page').then((m) => m.InvoicesPage) },
      { path: 'pharmacy', loadComponent: () => import('./pages/pharmacy.page').then((m) => m.PharmacyPage) },
      { path: 'lab', loadComponent: () => import('./pages/lab.page').then((m) => m.LabPage) }
    ]
  },
  { path: '**', redirectTo: '' }
];
