using MedCore.Application.Abstractions;
using MedCore.Domain;
using MedCore.Domain.Entities;
using MedCore.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MedCore.Api.Workers;

/// <summary>
/// Seeds the demo dataset the PRD asks for: two hospitals, eight doctors across
/// specialisations, thirty patients, two weeks of appointment history, pharmacy
/// stock and a laboratory catalogue. Idempotent: it does nothing if any hospital
/// already exists.
/// </summary>
public static class DemoDataSeeder
{
    private const string DemoPassword = "MedCore@2026";

    public static async Task SeedDemoDataAsync(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MedCoreDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Seed");

        db.BypassTenantFilter = true;

        // The schema has to exist before anything can be seeded. Applying the
        // migration here means `docker compose up` works against an empty volume
        // without a separate deploy step. SQL Server only: the integration tests
        // run on SQLite, which has no migration history for this model.
        if (db.Database.IsSqlServer())
        {
            await db.Database.MigrateAsync();
        }
        else
        {
            // The migrations are written for SQL Server. The SQLite demo database
            // is created from the model instead, and rebuilt on every cold start.
            await db.Database.EnsureCreatedAsync();
        }

        if (await db.Hospitals.AnyAsync())
        {
            logger.LogInformation("Demo data already present, skipping seed");
            return;
        }

        var passwordHash = hasher.Hash(DemoPassword);
        var now = DateTimeOffset.UtcNow;
        var random = new Random(20261229);

        db.Users.Add(new User
        {
            Email = "superadmin@medcore.local",
            FirstName = "Platform",
            LastName = "Admin",
            PasswordHash = passwordHash,
            Role = Role.SuperAdmin,
            EmailVerifiedAt = now
        });

        var labCatalogue = new (string Code, string Name, string Category, string Unit, decimal Low, decimal High, decimal Price)[]
        {
            ("HGB", "Haemoglobin", "Haematology", "g/dL", 13.0m, 17.5m, 250m),
            ("WBC", "White Blood Cells", "Haematology", "10^3/uL", 4.0m, 11.0m, 300m),
            ("PLT", "Platelet Count", "Haematology", "10^3/uL", 150m, 450m, 300m),
            ("FBS", "Fasting Blood Sugar", "Biochemistry", "mg/dL", 70m, 100m, 200m),
            ("HBA1C", "HbA1c", "Biochemistry", "%", 4.0m, 5.6m, 550m),
            ("CREA", "Serum Creatinine", "Biochemistry", "mg/dL", 0.6m, 1.3m, 250m),
            ("TSH", "Thyroid Stimulating Hormone", "Hormones", "uIU/mL", 0.4m, 4.0m, 450m),
            ("URIC", "Uric Acid", "Biochemistry", "mg/dL", 3.5m, 7.2m, 220m)
        };

        foreach (var test in labCatalogue)
        {
            db.LabTests.Add(new LabTest
            {
                Code = test.Code,
                Name = test.Name,
                Category = test.Category,
                Unit = test.Unit,
                ReferenceLow = test.Low,
                ReferenceHigh = test.High,
                Price = test.Price
            });
        }

        var hospitalSeeds = new[]
        {
            new
            {
                Name = "Sunrise Multispeciality Hospital",
                Slug = "sunrise",
                Email = "admin@sunrise.medcore.local",
                Phone = "+912212345678",
                City = "Mumbai",
                State = "Maharashtra",
                Doctors = new[]
                {
                    ("Aarav", "Mehta", "Cardiology", "MD, DM (Cardiology)", 12, 900m),
                    ("Neha", "Kulkarni", "General Medicine", "MBBS, MD (Medicine)", 8, 600m),
                    ("Rohan", "Desai", "Orthopaedics", "MS (Orthopaedics)", 15, 800m),
                    ("Isha", "Nair", "Paediatrics", "MBBS, DCH", 6, 650m)
                }
            },
            new
            {
                Name = "Kaveri General Hospital",
                Slug = "kaveri",
                Email = "admin@kaveri.medcore.local",
                Phone = "+918022334455",
                City = "Bengaluru",
                State = "Karnataka",
                Doctors = new[]
                {
                    ("Vikram", "Rao", "Cardiology", "MD, DM (Cardiology)", 10, 850m),
                    ("Ananya", "Iyer", "General Medicine", "MBBS, MD (Medicine)", 7, 550m),
                    ("Karthik", "Shetty", "Orthopaedics", "MS (Orthopaedics)", 11, 750m),
                    ("Divya", "Menon", "Dermatology", "MBBS, MD (Dermatology)", 5, 600m)
                }
            }
        };

        var medicines = new (string Name, string Generic, MedicineForm Form, string Strength, decimal Price, int Reorder)[]
        {
            ("Paracetamol", "Acetaminophen", MedicineForm.Tablet, "500 mg", 3m, 100),
            ("Amoxicillin", "Amoxicillin", MedicineForm.Capsule, "500 mg", 9m, 80),
            ("Amlodipine", "Amlodipine", MedicineForm.Tablet, "5 mg", 4m, 60),
            ("Metformin", "Metformin", MedicineForm.Tablet, "500 mg", 3.5m, 90),
            ("Atorvastatin", "Atorvastatin", MedicineForm.Tablet, "10 mg", 6m, 50),
            ("Salbutamol", "Salbutamol", MedicineForm.Inhaler, "100 mcg", 145m, 20),
            ("Cetirizine", "Cetirizine", MedicineForm.Tablet, "10 mg", 2.5m, 70),
            ("Omeprazole", "Omeprazole", MedicineForm.Capsule, "20 mg", 5m, 60),
            ("Ibuprofen", "Ibuprofen", MedicineForm.Tablet, "400 mg", 3m, 80),
            ("ORS", "Oral Rehydration Salts", MedicineForm.Syrup, "1 sachet", 18m, 40)
        };

        var patientFirstNames = new[]
        {
            "Rahul", "Priya", "Sanjay", "Meera", "Arjun", "Kavya", "Aditya", "Sneha", "Manish", "Pooja",
            "Ravi", "Anjali", "Suresh", "Deepa", "Nikhil", "Ritu", "Amit", "Shreya", "Gaurav", "Nisha",
            "Varun", "Tanvi", "Harsh", "Ira", "Yash", "Sakshi", "Dev", "Mira", "Kabir", "Alia"
        };
        var patientLastNames = new[]
        {
            "Sharma", "Patil", "Verma", "Joshi", "Reddy", "Bhat", "Gupta", "Deshmukh", "Kumar", "Shah",
            "Pillai", "Chopra", "Rao", "Sinha", "Kapoor", "Nair"
        };

        var patientIndex = 0;
        foreach (var seed in hospitalSeeds)
        {
            var hospital = new Hospital
            {
                Name = seed.Name,
                Slug = seed.Slug,
                Email = seed.Email,
                Phone = seed.Phone,
                Status = HospitalStatus.Verified,
                VerifiedAt = now.AddDays(-40),
                RegistrationNo = $"MH-{random.Next(100000, 999999)}",
                Address = new Address
                {
                    Line1 = "1 Health Avenue",
                    City = seed.City,
                    State = seed.State,
                    PostalCode = seed.Slug == "sunrise" ? "400001" : "560001"
                }
            };
            db.Hospitals.Add(hospital);

            var departments = new List<Department>();
            foreach (var (code, name) in new[]
                     {
                         ("CARD", "Cardiology"), ("GENM", "General Medicine"),
                         ("ORTH", "Orthopaedics"), ("PAED", "Paediatrics"), ("DERM", "Dermatology")
                     })
            {
                var department = new Department { HospitalId = hospital.Id, Name = name, Code = code };
                departments.Add(department);
                db.Departments.Add(department);
            }

            db.Users.Add(new User
            {
                Email = seed.Email,
                FirstName = "Hospital",
                LastName = "Admin",
                PasswordHash = passwordHash,
                Role = Role.HospitalAdmin,
                HospitalId = hospital.Id,
                EmailVerifiedAt = now.AddDays(-40)
            });

            db.Users.Add(new User
            {
                Email = $"reception.{seed.Slug}@medcore.local",
                FirstName = "Front",
                LastName = "Desk",
                PasswordHash = passwordHash,
                Role = Role.Receptionist,
                HospitalId = hospital.Id,
                EmailVerifiedAt = now.AddDays(-30)
            });

            db.Users.Add(new User
            {
                Email = $"lab.{seed.Slug}@medcore.local",
                FirstName = "Lab",
                LastName = "Technician",
                PasswordHash = passwordHash,
                Role = Role.LabTechnician,
                HospitalId = hospital.Id,
                EmailVerifiedAt = now.AddDays(-30)
            });

            db.Users.Add(new User
            {
                Email = $"pharmacy.{seed.Slug}@medcore.local",
                FirstName = "Chief",
                LastName = "Pharmacist",
                PasswordHash = passwordHash,
                Role = Role.Pharmacist,
                HospitalId = hospital.Id,
                EmailVerifiedAt = now.AddDays(-30)
            });

            foreach (var roomNo in new[] { "101", "102", "201", "202", "ICU-1" })
            {
                db.Rooms.Add(new Room
                {
                    HospitalId = hospital.Id,
                    RoomNo = roomNo,
                    Type = roomNo.StartsWith("ICU") ? RoomType.IntensiveCare : RoomType.Private,
                    Capacity = roomNo.StartsWith("ICU") ? 2 : 1,
                    OccupiedBeds = random.Next(0, 2),
                    DailyRate = roomNo.StartsWith("ICU") ? 8500m : 3200m,
                    DepartmentId = departments[0].Id
                });
            }

            var doctorRecords = new List<Doctor>();
            var doctorIndex = 0;
            foreach (var (firstName, lastName, specialisation, qualification, experience, fee) in seed.Doctors)
            {
                var user = new User
                {
                    Email = $"doctor{++doctorIndex}.{seed.Slug}@medcore.local",
                    FirstName = firstName,
                    LastName = lastName,
                    PasswordHash = passwordHash,
                    Role = Role.Doctor,
                    HospitalId = hospital.Id,
                    EmailVerifiedAt = now.AddDays(-35)
                };
                db.Users.Add(user);

                var department = departments.FirstOrDefault(d => d.Name == specialisation) ?? departments[1];
                var doctor = new Doctor
                {
                    UserId = user.Id,
                    HospitalId = hospital.Id,
                    DepartmentId = department.Id,
                    Specialisation = specialisation,
                    LicenseNo = $"MCI-{seed.Slug[..3].ToUpperInvariant()}-{1000 + doctorIndex}",
                    Qualification = qualification,
                    ExperienceYears = experience,
                    ConsultationFee = fee,
                    Bio = $"{specialisation} consultant with {experience} years of clinical experience."
                };
                doctorRecords.Add(doctor);
                db.Doctors.Add(doctor);

                foreach (var day in new[] { 1, 2, 3, 4, 5 })
                {
                    db.DoctorAvailability.Add(new DoctorAvailability
                    {
                        DoctorId = doctor.Id,
                        DayOfWeek = day,
                        StartMinute = 9 * 60,
                        EndMinute = 13 * 60,
                        SlotMinutes = 30
                    });
                    db.DoctorAvailability.Add(new DoctorAvailability
                    {
                        DoctorId = doctor.Id,
                        DayOfWeek = day,
                        StartMinute = 15 * 60,
                        EndMinute = 18 * 60,
                        SlotMinutes = 30
                    });
                }
            }

            var patients = new List<Patient>();
            for (var i = 0; i < 15; i++)
            {
                var first = patientFirstNames[patientIndex % patientFirstNames.Length];
                var last = patientLastNames[patientIndex % patientLastNames.Length];
                patientIndex++;

                var patient = new Patient
                {
                    HospitalId = hospital.Id,
                    Mrn = $"MRN-{(patients.Count + 1):D6}",
                    FirstName = first,
                    LastName = last,
                    DateOfBirth = DateOnly.FromDateTime(now.UtcDateTime).AddYears(-random.Next(18, 75)).AddDays(-random.Next(0, 365)),
                    Gender = i % 2 == 0 ? Gender.Male : Gender.Female,
                    BloodGroup = new[] { "A+", "B+", "O+", "AB+", "O-" }[i % 5],
                    Phone = $"+9198{random.Next(10000000, 99999999)}",
                    Email = $"{first.ToLowerInvariant()}.{last.ToLowerInvariant()}{i}@example.com",
                    EmergencyName = "Family contact",
                    EmergencyPhone = $"+9197{random.Next(10000000, 99999999)}",
                    CreatedAt = now.AddDays(-random.Next(1, 30))
                };
                patients.Add(patient);
                db.Patients.Add(patient);

                if (i % 5 == 0)
                {
                    db.PatientAllergies.Add(new PatientAllergy
                    {
                        PatientId = patient.Id,
                        Allergen = "Penicillin",
                        Reaction = "Rash",
                        Severity = "Moderate"
                    });
                }
            }

            foreach (var (name, generic, form, strength, price, reorder) in medicines)
            {
                var medicine = new Medicine
                {
                    HospitalId = hospital.Id,
                    Name = name,
                    GenericName = generic,
                    Form = form,
                    Strength = strength,
                    Unit = form == MedicineForm.Syrup ? "bottle" : "tablet",
                    UnitPrice = price,
                    ReorderLevel = reorder
                };
                db.Medicines.Add(medicine);

                db.MedicineBatches.Add(new MedicineBatch
                {
                    MedicineId = medicine.Id,
                    BatchNo = $"B{random.Next(1000, 9999)}",
                    ManufacturedOn = DateOnly.FromDateTime(now.UtcDateTime).AddMonths(-6),
                    ExpiryDate = DateOnly.FromDateTime(now.UtcDateTime).AddMonths(random.Next(2, 24)),
                    Quantity = random.Next(40, 400),
                    UnitCost = price * 0.7m,
                    Mrp = price
                });
            }

            // Two weeks of history plus a week of upcoming slots.
            var createdBy = db.Users.Local.First(u => u.HospitalId == hospital.Id && u.Role == Role.Receptionist);
            for (var dayOffset = -13; dayOffset <= 7; dayOffset++)
            {
                var day = now.Date.AddDays(dayOffset);
                if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;

                var appointmentsToday = random.Next(2, 5);
                for (var slot = 0; slot < appointmentsToday; slot++)
                {
                    var doctor = doctorRecords[random.Next(doctorRecords.Count)];
                    var patient = patients[random.Next(patients.Count)];
                    var start = new DateTimeOffset(day.AddHours(9 + slot), TimeSpan.Zero).ToOffset(TimeSpan.FromMinutes(330));
                    if (await db.Appointments.AnyAsync(a => a.SlotKey == Appointment.BuildSlotKey(doctor.Id, start))) continue;

                    var status = dayOffset < 0
                        ? (random.Next(10) == 0 ? AppointmentStatus.NoShow : AppointmentStatus.Completed)
                        : dayOffset == 0 ? AppointmentStatus.Confirmed : AppointmentStatus.Pending;

                    // History is written directly rather than through Book(), which
                    // (correctly) refuses to create an appointment in the past.
                    var appointment = new Appointment
                    {
                        HospitalId = hospital.Id,
                        PatientId = patient.Id,
                        DoctorId = doctor.Id,
                        DepartmentId = doctor.DepartmentId,
                        ScheduledStart = start.ToUniversalTime(),
                        ScheduledEnd = start.AddMinutes(30).ToUniversalTime(),
                        Type = AppointmentType.Opd,
                        CreatedById = createdBy.Id,
                        Reason = "Routine consultation",
                        SlotKey = status == AppointmentStatus.NoShow
                            ? Appointment.BuildSlotKey(doctor.Id, start.ToUniversalTime())
                            : Appointment.BuildSlotKey(doctor.Id, start.ToUniversalTime()),
                        CreatedAt = start
                    };

                    appointment.Status = status;
                    if (status == AppointmentStatus.Completed)
                    {
                        appointment.StartedAt = start;
                        appointment.CompletedAt = start.AddMinutes(25);
                    }
                    db.Appointments.Add(appointment);

                    if (status == AppointmentStatus.Completed)
                    {
                        var invoice = new Invoice
                        {
                            HospitalId = hospital.Id,
                            InvoiceNo = $"INV-{now.Year}-{random.Next(10000, 99999)}",
                            PatientId = patient.Id,
                            AppointmentId = appointment.Id,
                            CreatedById = createdBy.Id,
                            CreatedAt = start,
                            IssuedAt = start
                        };
                        invoice.AddItem(InvoiceItemCategory.Consultation, $"Consultation - {doctor.Specialisation}", 1, doctor.ConsultationFee);
                        if (random.Next(2) == 0)
                            invoice.AddItem(InvoiceItemCategory.Laboratory, "Haemoglobin", 1, 250m);
                        invoice.Issue(start);
                        if (random.Next(3) != 0)
                        {
                            var payment = new Payment
                            {
                                HospitalId = hospital.Id,
                                InvoiceId = invoice.Id,
                                Provider = PaymentProvider.Cash,
                                Amount = invoice.Total,
                                CreatedAt = start.AddMinutes(30)
                            };
                            payment.Succeed(null, start.AddMinutes(30));
                            invoice.Payments.Add(payment);
                            invoice.ApplyPayment(payment.Amount);
                        }
                        db.Invoices.Add(invoice);
                    }
                }
            }
        }

        await db.SaveChangesAsync();
        logger.LogInformation("Seeded demo data: 2 hospitals, 8 doctors, 30 patients, appointment history, stock and lab catalogue");
    }
}
