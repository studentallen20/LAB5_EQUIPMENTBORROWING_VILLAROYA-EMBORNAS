using EquipmentBorrowing.Api.Dtos;
using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EquipmentBorrowing.Api.Controllers;

/// <summary>
/// Development-only controller for resetting the database to the controlled
/// acceptance test dataset (Section 3 of the Lab 5 specification).
/// </summary>
[ApiController]
[Route("api/v1/dev")]
public class DevController : ControllerBase
{
    private readonly EquipmentBorrowingDbContext _context;

    public DevController(EquipmentBorrowingDbContext context)
    {
        _context = context;
    }

    // POST /api/v1/dev/reset-database
    [HttpPost("reset-database")]
    public async Task<IActionResult> ResetDatabase(CancellationToken ct)
    {
        // 1. Clear all existing data
        _context.Borrowings.RemoveRange(await _context.Borrowings.ToListAsync(ct));
        _context.Equipment.RemoveRange(await _context.Equipment.ToListAsync(ct));
        _context.Students.RemoveRange(await _context.Students.ToListAsync(ct));
        await _context.SaveChangesAsync(ct);

        // 2. Reset identity sequences
        await _context.Database.ExecuteSqlRawAsync("ALTER SEQUENCE \"Students_Id_seq\" RESTART WITH 1;", ct);
        await _context.Database.ExecuteSqlRawAsync("ALTER SEQUENCE \"Equipment_Id_seq\" RESTART WITH 1;", ct);
        await _context.Database.ExecuteSqlRawAsync("ALTER SEQUENCE \"Borrowings_Id_seq\" RESTART WITH 1;", ct);

        // 3. Seed Section 3 controlled dataset
        // Students S1-S4
        var s1 = new Student("ST-100", "Ada Cruz", "ada@campus.edu", isEligibleToBorrow: true);
        var s2 = new Student("ST-200", "Ben Diaz", "ben@campus.edu", isEligibleToBorrow: false);
        var s3 = new Student("ST-300", "Cara Lim", "cara@campus.edu", isEligibleToBorrow: true);
        var s4 = new Student("ST-400", "Dani Ong", "dani@campus.edu", isEligibleToBorrow: true);
        await _context.Students.AddRangeAsync(new[] { s1, s2, s3, s4 }, ct);
        await _context.SaveChangesAsync(ct);

        // Equipment E1-E7
        var e1 = new Equipment("EQ-001", "Camera", "DSLR Camera", isAvailable: false);
        var e2 = new Equipment("EQ-002", "Laptop", "Dell Laptop", isAvailable: true);
        var e3 = new Equipment("EQ-003", "Projector", "Epson Projector", isAvailable: true);
        var e4 = new Equipment("EQ-004", "Tablet", "iPad Tablet", isAvailable: false);
        var e5 = new Equipment("EQ-005", "Microphone", "Wireless Microphone", isAvailable: false);
        var e6 = new Equipment("EQ-006", "Tripod", "Camera Tripod", isAvailable: true);
        var e7 = new Equipment("EQ-007", "Speaker", "Bluetooth Speaker", isAvailable: true);
        await _context.Equipment.AddRangeAsync(new[] { e1, e2, e3, e4, e5, e6, e7 }, ct);
        await _context.SaveChangesAsync(ct);

        // Borrowings (matching Section 3 dataset)
        var borrowings = new List<Borrowing>
        {
            // S1 active loan: Camera (E1), borrowed 2026-11-01, expected 2026-11-09
            new(s1.Id, e1.Id,
                new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 11, 9, 0, 0, 0, DateTimeKind.Utc))
            { Status = BorrowingStatus.Active },

            // S1 returned loan: Projector (E3), borrowed 2026-11-01, expected 2026-11-08, returned 2026-11-08
            new(s1.Id, e3.Id,
                new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 11, 8, 0, 0, 0, DateTimeKind.Utc))
            {
                Status = BorrowingStatus.Returned,
                ReturnDate = new DateTime(2026, 11, 8, 0, 0, 0, DateTimeKind.Utc)
            },

            // S3 active loan: Tablet (E4), borrowed 2026-11-05, expected 2026-11-12
            new(s3.Id, e4.Id,
                new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 11, 12, 0, 0, 0, DateTimeKind.Utc))
            { Status = BorrowingStatus.Active },

            // S3 active loan: Microphone (E5), borrowed 2026-11-05, expected 2026-11-12
            new(s3.Id, e5.Id,
                new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 11, 12, 0, 0, 0, DateTimeKind.Utc))
            { Status = BorrowingStatus.Active }
        };

        await _context.Borrowings.AddRangeAsync(borrowings, ct);
        await _context.SaveChangesAsync(ct);

        return Ok(new
        {
            message = "Database reset to Section 3 controlled dataset.",
            students = 4,
            equipment = 7,
            borrowings = 4
        });
    }
}
