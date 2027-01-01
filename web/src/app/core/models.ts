export type Role =
  | 'SuperAdmin'
  | 'HospitalAdmin'
  | 'Doctor'
  | 'Nurse'
  | 'Receptionist'
  | 'LabTechnician'
  | 'Pharmacist'
  | 'Accountant'
  | 'Patient';

export interface Envelope<T> {
  success: boolean;
  data: T;
  message?: string;
  meta?: { page: number; limit: number; total: number; totalPages: number };
}

export interface ApiError {
  code: string;
  message: string;
  details?: Record<string, string[]>;
}

export interface Profile {
  id: string;
  email: string;
  fullName: string;
  role: Role;
  hospitalId: string | null;
  hospitalName: string | null;
  emailVerified: boolean;
  phoneVerified: boolean;
  permissions: string[];
}

export interface AuthResult {
  accessToken: string;
  expiresIn: number;
  refreshToken: string;
  user: Profile;
}

export interface Patient {
  id: string;
  mrn: string;
  fullName: string;
  dateOfBirth: string;
  age: number;
  gender: string;
  bloodGroup: string | null;
  phone: string | null;
  email: string | null;
  hasPortalAccount: boolean;
}

export interface PatientDetail {
  patient: Patient;
  emergencyName: string | null;
  emergencyPhone: string | null;
  insuranceProvider: string | null;
  insurancePolicyNo: string | null;
  allergies: { id: string; allergen: string; reaction: string | null; severity: string | null }[];
  visitCount: number;
  lastVisit: string | null;
}

export interface Doctor {
  id: string;
  userId: string;
  fullName: string;
  email: string;
  phone: string | null;
  department: string | null;
  departmentId: string | null;
  specialisation: string;
  licenseNo: string;
  qualification: string;
  experienceYears: number;
  consultationFee: number;
  isAcceptingPatients: boolean;
}

export type AppointmentStatus = 'Pending' | 'Confirmed' | 'InProgress' | 'Completed' | 'Cancelled' | 'NoShow';

export interface Appointment {
  id: string;
  patientId: string;
  patientName: string;
  patientMrn: string;
  doctorId: string;
  doctorName: string;
  department: string | null;
  start: string;
  end: string;
  status: AppointmentStatus;
  type: 'Opd' | 'FollowUp' | 'Emergency';
  reason: string | null;
  hasMedicalRecord: boolean;
}

export interface Slot {
  start: string;
  end: string;
  available: boolean;
}

export interface MedicalRecord {
  id: string;
  appointmentId: string;
  patientId: string;
  patientName: string;
  doctorId: string;
  doctorName: string;
  chiefComplaint: string;
  symptoms: string | null;
  diagnosis: string | null;
  icd10Codes: string[];
  treatmentPlan: string | null;
  notes: string | null;
  followUpDate: string | null;
  createdAt: string;
  vitals: {
    bpSystolic: number | null;
    bpDiastolic: number | null;
    pulse: number | null;
    temperatureC: number | null;
    spo2: number | null;
    heightCm: number | null;
    weightKg: number | null;
    bmi: number | null;
    recordedByName: string | null;
    recordedAt: string;
  } | null;
  prescriptionCount: number;
  labOrderCount: number;
}

export interface Invoice {
  id: string;
  invoiceNo: string;
  patientId: string;
  patientName: string;
  status: 'Draft' | 'Issued' | 'PartiallyPaid' | 'Paid' | 'Cancelled';
  subtotal: number;
  discount: number;
  tax: number;
  total: number;
  amountPaid: number;
  balance: number;
  issuedAt: string | null;
  dueAt: string | null;
  items: { id: string; category: string; description: string; quantity: number; unitPrice: number; lineTotal: number }[];
  payments: { id: string; provider: string; amount: number; status: string; paidAt: string | null; reference: string | null }[];
}

export interface Medicine {
  id: string;
  name: string;
  genericName: string | null;
  form: string;
  strength: string;
  unit: string;
  reorderLevel: number;
  unitPrice: number;
  totalQuantity: number;
  lowStock: boolean;
  nearestExpiry: string | null;
}

export interface LabOrder {
  id: string;
  patientId: string;
  patientName: string;
  doctorName: string;
  status: string;
  priority: string;
  orderedAt: string;
  approvedAt: string | null;
  items: { id: string; testCode: string; testName: string; status: string }[];
  results: { id: string; testName: string; value: string; unit: string | null; flag: string }[];
}

export interface DashboardSummary {
  revenueToday: number;
  appointmentsToday: number;
  patientsToday: number;
  occupiedBeds: number;
  totalBeds: number;
  activeDoctors: number;
  lowStockMedicines: number;
  pendingLabApprovals: number;
}

/** What the numbers cover: one hospital, or every hospital on the platform. */
export interface AnalyticsScope {
  kind: 'hospital' | 'platform';
  hospitalId: string | null;
  hospitalName: string | null;
}

export interface HospitalSummary {
  hospitalId: string;
  hospitalName: string;
  status: string;
  summary: DashboardSummary;
}

export interface AnalyticsOverview {
  summary: DashboardSummary;
  revenueLast7Days: { label: string; value: number }[];
  appointmentVolumeLast7Days: { label: string; value: number }[];
  departmentLoad: { department: string; appointments: number; doctors: number }[];
  patientGrowthLast30Days: { label: string; value: number }[];
  scope: AnalyticsScope;
  hospitals: HospitalSummary[];
}

export interface Notification {
  id: string;
  type: string;
  title: string;
  body: string;
  entityType: string | null;
  entityId: string | null;
  createdAt: string;
  readAt: string | null;
}
