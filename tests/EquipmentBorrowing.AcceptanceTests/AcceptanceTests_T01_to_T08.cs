using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using EquipmentBorrowing.Desktop.ApiClient;
using EquipmentBorrowing.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EquipmentBorrowing.AcceptanceTests;

public class AcceptanceTests_T01_to_T08 : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public AcceptanceTests_T01_to_T08(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
        _client = _factory.CreateClient();
    }

    private async Task ResetDatasetAsync()
    {
        var resp = await _client.PostAsync("/api/v1/dev/reset-database", null);
        resp.EnsureSuccessStatusCode();
    }

    private EquipmentBorrowingDbContext CreateFreshDbContext()
    {
        using var scope = _factory.Services.CreateScope();
        var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var connStr = config.GetConnectionString("DefaultConnection")!;
        var options = new DbContextOptionsBuilder<EquipmentBorrowingDbContext>()
            .UseNpgsql(connStr)
            .Options;
        return new EquipmentBorrowingDbContext(options);
    }

    private static string FutureDate(int daysAhead = 5) =>
        DateOnly.FromDateTime(DateTime.UtcNow.AddDays(daysAhead)).ToString("yyyy-MM-dd");

    private static string PastOrTodayDate(int daysOffset = 0) =>
        DateOnly.FromDateTime(DateTime.UtcNow.AddDays(daysOffset)).ToString("yyyy-MM-dd");

    // ==================== T01: Independent API Reads & OpenAPI ====================
    [Fact]
    public async Task T01_IndependentApiReads_And_OpenApiContract()
    {
        await ResetDatasetAsync();

        // 1. GET equipment, available=true, students, S1, E1, known borrowing
        var eqAll = await _client.GetFromJsonAsync<List<EquipmentDto>>("/api/v1/equipment", _jsonOptions);
        Assert.NotNull(eqAll);
        Assert.Equal(7, eqAll!.Count);

        var eqAvail = await _client.GetFromJsonAsync<List<EquipmentDto>>("/api/v1/equipment?available=true", _jsonOptions);
        Assert.NotNull(eqAvail);
        Assert.Equal(4, eqAvail!.Count); // E2, E3, E6, E7 (excludes E1, E4, E5)
        Assert.DoesNotContain(eqAvail, e => e.EquipmentCode is "EQ-001" or "EQ-004" or "EQ-005");

        var students = await _client.GetFromJsonAsync<List<StudentDto>>("/api/v1/students", _jsonOptions);
        Assert.NotNull(students);
        Assert.Equal(4, students!.Count);
        var s1 = students.First(s => s.StudentNumber == "ST-100");
        var s4 = students.First(s => s.StudentNumber == "ST-400");
        var e1 = eqAll.First(e => e.EquipmentCode == "EQ-001");

        var s1Detail = await _client.GetFromJsonAsync<StudentDto>($"/api/v1/students/{s1.Id}", _jsonOptions);
        Assert.Equal("Ada Cruz", s1Detail!.FullName);

        var e1Detail = await _client.GetFromJsonAsync<EquipmentDto>($"/api/v1/equipment/{e1.Id}", _jsonOptions);
        Assert.Equal("Camera", e1Detail!.Name);

        // 2. GET S1 & E1 histories + known borrowing
        var s1History = await _client.GetFromJsonAsync<List<BorrowingDto>>($"/api/v1/students/{s1.Id}/borrowings", _jsonOptions);
        Assert.Equal(2, s1History!.Count);

        var e1History = await _client.GetFromJsonAsync<List<BorrowingDto>>($"/api/v1/equipment/{e1.Id}/borrowings", _jsonOptions);
        Assert.Single(e1History!);

        var b1 = await _client.GetFromJsonAsync<BorrowingDto>($"/api/v1/borrowings/{e1History[0].Id}", _jsonOptions);
        Assert.Equal("Active", b1!.Status);

        // 3. Unknown IDs (404), empty history ([]), wrong route (404), wrong method (405)
        var s4History = await _client.GetFromJsonAsync<List<BorrowingDto>>($"/api/v1/students/{s4.Id}/borrowings", _jsonOptions);
        Assert.Empty(s4History!);

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/v1/students/99999")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/v1/equipment/99999")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/v1/borrowings/99999")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/v1/nonexistent")).StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await _client.DeleteAsync($"/api/v1/students/{s1.Id}")).StatusCode);

        // Malformed boolean on API-01
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/api/v1/equipment?available=notabool")).StatusCode);

        // 4. OpenAPI document retrieval
        var openApiResp = await _client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApiResp.StatusCode);
        var openApiJson = await openApiResp.Content.ReadAsStringAsync();
        Assert.Contains("/api/v1/equipment", openApiJson);
        Assert.Contains("/api/v1/students", openApiJson);
        Assert.Contains("/api/v1/borrowings", openApiJson);
        Assert.Contains("/api/v1/checkout-requests", openApiJson);
    }

    // ==================== T02: Student Management & Eligibility ====================
    [Fact]
    public async Task T02_StudentManagement_Uniqueness_And_Eligibility()
    {
        await ResetDatasetAsync();

        // 1. POST ST-500 with null contact, GET Location, PUT update
        var createResp = await _client.PostAsJsonAsync("/api/v1/students",
            new { studentNumber = "ST-500", fullName = "Elena Reyes", contact = (string?)null });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        Assert.NotNull(createResp.Headers.Location);

        var created = await _client.GetFromJsonAsync<StudentDto>(createResp.Headers.Location!, _jsonOptions);
        Assert.Equal("ST-500", created!.StudentNumber);
        Assert.Null(created.Contact);
        Assert.True(created.IsEligible);

        var putResp = await _client.PutAsJsonAsync($"/api/v1/students/{created.Id}",
            new { studentNumber = "ST-500", fullName = "Elena M. Reyes", contact = "elena@campus.edu" });
        Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);

        // 2. Blank name (400) and duplicate ' st-100 ' (409)
        var blankResp = await _client.PostAsJsonAsync("/api/v1/students",
            new { studentNumber = "ST-501", fullName = "   ", contact = (string?)null });
        Assert.Equal(HttpStatusCode.BadRequest, blankResp.StatusCode);

        var dupResp = await _client.PostAsJsonAsync("/api/v1/students",
            new { studentNumber = " st-100 ", fullName = "Duplicate", contact = (string?)null });
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

        // 3. Restrict S1, attempt borrow (409), return E1 (200), permit S1, retry borrow (201), repeat eligibility (200)
        var students = await _client.GetFromJsonAsync<List<StudentDto>>("/api/v1/students", _jsonOptions);
        var s1 = students!.First(s => s.StudentNumber == "ST-100");
        var eqList = await _client.GetFromJsonAsync<List<EquipmentDto>>("/api/v1/equipment", _jsonOptions);
        var e2 = eqList!.First(e => e.EquipmentCode == "EQ-002");

        var restrictResp = await _client.PatchAsJsonAsync($"/api/v1/students/{s1.Id}/eligibility", new { isEligible = false });
        Assert.Equal(HttpStatusCode.OK, restrictResp.StatusCode);

        var blockedBorrow = await _client.PostAsJsonAsync("/api/v1/borrowings",
            new { studentId = s1.Id, equipmentId = e2.Id, expectedReturnDate = FutureDate(3) });
        Assert.Equal(HttpStatusCode.Conflict, blockedBorrow.StatusCode);

        // Return S1's active borrowing of E1 while restricted
        var s1History = await _client.GetFromJsonAsync<List<BorrowingDto>>($"/api/v1/students/{s1.Id}/borrowings", _jsonOptions);
        var activeLoan = s1History!.First(b => b.IsActive);
        var retResp = await _client.PostAsJsonAsync($"/api/v1/borrowings/{activeLoan.Id}/return", new { });
        Assert.Equal(HttpStatusCode.OK, retResp.StatusCode);

        // Permit S1 and retry borrow
        Assert.Equal(HttpStatusCode.OK, (await _client.PatchAsJsonAsync($"/api/v1/students/{s1.Id}/eligibility", new { isEligible = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.PatchAsJsonAsync($"/api/v1/students/{s1.Id}/eligibility", new { isEligible = true })).StatusCode);

        var validBorrow = await _client.PostAsJsonAsync("/api/v1/borrowings",
            new { studentId = s1.Id, equipmentId = e2.Id, expectedReturnDate = FutureDate(3) });
        Assert.Equal(HttpStatusCode.Created, validBorrow.StatusCode);

        // Fresh DB verification
        await using var db = CreateFreshDbContext();
        var dbStudent = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.StudentNumber == "ST-500");
        Assert.NotNull(dbStudent);
        Assert.Equal("Elena M. Reyes", dbStudent!.Name);
    }

    // ==================== T03: Equipment Management & Protected Fields ====================
    [Fact]
    public async Task T03_EquipmentManagement_And_ProtectedFields()
    {
        await ResetDatasetAsync();

        // 1. POST EQ-008 with null description, GET Location, PUT edit
        var createResp = await _client.PostAsJsonAsync("/api/v1/equipment",
            new { equipmentCode = "EQ-008", name = "Audio Recorder", description = (string?)null });
        Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
        var created = await _client.GetFromJsonAsync<EquipmentDto>(createResp.Headers.Location!, _jsonOptions);
        Assert.True(created!.IsAvailable);
        Assert.Null(created.Description);

        var putResp = await _client.PutAsJsonAsync($"/api/v1/equipment/{created.Id}",
            new { equipmentCode = "EQ-008", name = "Zoom H4n Recorder", description = "Portable recorder" });
        Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);

        // 2. PUT E1 descriptive change; blank name (400), duplicate ' eq-001 ' (409), isAvailable in body (400)
        var eqList = await _client.GetFromJsonAsync<List<EquipmentDto>>("/api/v1/equipment", _jsonOptions);
        var e1 = eqList!.First(e => e.EquipmentCode == "EQ-001");

        var editE1 = await _client.PutAsJsonAsync($"/api/v1/equipment/{e1.Id}",
            new { equipmentCode = "EQ-001", name = "Camera HD", description = "Updated desc" });
        Assert.Equal(HttpStatusCode.OK, editE1.StatusCode);
        var updatedE1 = await editE1.Content.ReadFromJsonAsync<EquipmentDto>(_jsonOptions);
        Assert.False(updatedE1!.IsAvailable); // Remains unavailable

        var blankName = await _client.PutAsJsonAsync($"/api/v1/equipment/{e1.Id}",
            new { equipmentCode = "EQ-001", name = "  ", description = "desc" });
        Assert.Equal(HttpStatusCode.BadRequest, blankName.StatusCode);

        var dupCode = await _client.PostAsJsonAsync("/api/v1/equipment",
            new { equipmentCode = " eq-001 ", name = "Dup", description = (string?)null });
        Assert.Equal(HttpStatusCode.Conflict, dupCode.StatusCode);

        var protectedFieldResp = await _client.PutAsJsonAsync($"/api/v1/equipment/{e1.Id}",
            new { equipmentCode = "EQ-001", name = "Camera HD", description = "desc", isAvailable = true });
        Assert.Equal(HttpStatusCode.BadRequest, protectedFieldResp.StatusCode);
    }

    // ==================== T04: Single Borrowing & Return ====================
    [Fact]
    public async Task T04_SingleBorrowing_And_Return_Persistence()
    {
        await ResetDatasetAsync();

        var students = await _client.GetFromJsonAsync<List<StudentDto>>("/api/v1/students", _jsonOptions);
        var equipment = await _client.GetFromJsonAsync<List<EquipmentDto>>("/api/v1/equipment", _jsonOptions);
        var s4 = students!.First(s => s.StudentNumber == "ST-400");
        var s2 = students!.First(s => s.StudentNumber == "ST-200");
        var e2 = equipment!.First(e => e.EquipmentCode == "EQ-002");
        var e1 = equipment!.First(e => e.EquipmentCode == "EQ-001");

        // 1. POST S4/E2
        var borrowResp = await _client.PostAsJsonAsync("/api/v1/borrowings",
            new { studentId = s4.Id, equipmentId = e2.Id, expectedReturnDate = FutureDate(2) });
        Assert.Equal(HttpStatusCode.Created, borrowResp.StatusCode);
        var created = await _client.GetFromJsonAsync<BorrowingDto>(borrowResp.Headers.Location!, _jsonOptions);
        Assert.Equal("Active", created!.Status);

        // 2. Reject ineligible S2 (409), unavailable E1 (409), missing ID (404), invalid date (400)
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync("/api/v1/borrowings",
            new { studentId = s2.Id, equipmentId = e2.Id, expectedReturnDate = FutureDate(2) })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync("/api/v1/borrowings",
            new { studentId = s4.Id, equipmentId = e1.Id, expectedReturnDate = FutureDate(2) })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PostAsJsonAsync("/api/v1/borrowings",
            new { studentId = 9999, equipmentId = e2.Id, expectedReturnDate = FutureDate(2) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/v1/borrowings",
            new { studentId = s4.Id, equipmentId = e2.Id, expectedReturnDate = PastOrTodayDate(0) })).StatusCode);

        // 3. Return created borrowing, GET it, repeat return (409)
        var retResp = await _client.PostAsJsonAsync($"/api/v1/borrowings/{created.Id}/return", new { });
        Assert.Equal(HttpStatusCode.OK, retResp.StatusCode);
        var returned = await _client.GetFromJsonAsync<BorrowingDto>($"/api/v1/borrowings/{created.Id}", _jsonOptions);
        Assert.Equal("Returned", returned!.Status);
        Assert.NotNull(returned.ActualReturnDate);

        var repeatRet = await _client.PostAsJsonAsync($"/api/v1/borrowings/{created.Id}/return", new { });
        Assert.Equal(HttpStatusCode.Conflict, repeatRet.StatusCode);

        // Fresh DB verification
        await using var db = CreateFreshDbContext();
        var dbEq2 = await db.Equipment.AsNoTracking().FirstAsync(e => e.Id == e2.Id);
        Assert.True(dbEq2.IsAvailable);
    }

    // ==================== T05: Multi-Item Checkout, Limit & Atomic Rollback ====================
    [Fact]
    public async Task T05_MultiItemCheckout_Limit_And_AtomicRollback()
    {
        // 1. S4 checks out E2 + E6
        await ResetDatasetAsync();
        var students = await _client.GetFromJsonAsync<List<StudentDto>>("/api/v1/students", _jsonOptions);
        var equipment = await _client.GetFromJsonAsync<List<EquipmentDto>>("/api/v1/equipment", _jsonOptions);
        var s1 = students!.First(s => s.StudentNumber == "ST-100");
        var s2 = students!.First(s => s.StudentNumber == "ST-200");
        var s3 = students!.First(s => s.StudentNumber == "ST-300");
        var s4 = students!.First(s => s.StudentNumber == "ST-400");
        var e1 = equipment!.First(e => e.EquipmentCode == "EQ-001");
        var e2 = equipment!.First(e => e.EquipmentCode == "EQ-002");
        var e6 = equipment!.First(e => e.EquipmentCode == "EQ-006");

        var okMulti = await _client.PostAsJsonAsync("/api/v1/checkout-requests",
            new { studentId = s4.Id, equipmentIds = new[] { e2.Id, e6.Id }, expectedReturnDate = FutureDate(2) });
        Assert.Equal(HttpStatusCode.Created, okMulti.StatusCode);

        // 2a. Reset; API-10 S3 (2 active) + E2 -> 201 (3 active)
        await ResetDatasetAsync();
        Assert.Equal(HttpStatusCode.Created, (await _client.PostAsJsonAsync("/api/v1/borrowings",
            new { studentId = s3.Id, equipmentId = e2.Id, expectedReturnDate = FutureDate(2) })).StatusCode);

        // 2b. Reset; API-11 S1 (1 active) + E2/E6 -> 201 (3 active)
        await ResetDatasetAsync();
        Assert.Equal(HttpStatusCode.Created, (await _client.PostAsJsonAsync("/api/v1/checkout-requests",
            new { studentId = s1.Id, equipmentIds = new[] { e2.Id, e6.Id }, expectedReturnDate = FutureDate(2) })).StatusCode);

        // 2c. Reset; API-11 S3 (2 active) + E2/E6 -> 409 over-limit
        await ResetDatasetAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync("/api/v1/checkout-requests",
            new { studentId = s3.Id, equipmentIds = new[] { e2.Id, e6.Id }, expectedReturnDate = FutureDate(2) })).StatusCode);

        // 3. Invalid inputs (duplicates 400, 1 item 400, E1+E2 409, S2 409, missing 404, invalid date 400)
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/v1/checkout-requests",
            new { studentId = s4.Id, equipmentIds = new[] { e2.Id, e2.Id }, expectedReturnDate = FutureDate(2) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/v1/checkout-requests",
            new { studentId = s4.Id, equipmentIds = new[] { e2.Id }, expectedReturnDate = FutureDate(2) })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync("/api/v1/checkout-requests",
            new { studentId = s4.Id, equipmentIds = new[] { e1.Id, e2.Id }, expectedReturnDate = FutureDate(2) })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.PostAsJsonAsync("/api/v1/checkout-requests",
            new { studentId = s2.Id, equipmentIds = new[] { e2.Id, e6.Id }, expectedReturnDate = FutureDate(2) })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.PostAsJsonAsync("/api/v1/checkout-requests",
            new { studentId = 9999, equipmentIds = new[] { e2.Id, e6.Id }, expectedReturnDate = FutureDate(2) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PostAsJsonAsync("/api/v1/checkout-requests",
            new { studentId = s4.Id, equipmentIds = new[] { e2.Id, e6.Id }, expectedReturnDate = PastOrTodayDate(-1) })).StatusCode);

        // 4. Mid-transaction fault injection -> 500 + fresh DB read proves zero partial writes!
        await ResetDatasetAsync();
        var faultResp = await _client.PostAsJsonAsync("/api/v1/checkout-requests?simulateFault=true",
            new { studentId = s4.Id, equipmentIds = new[] { e2.Id, e6.Id }, expectedReturnDate = FutureDate(2) });
        Assert.Equal(HttpStatusCode.InternalServerError, faultResp.StatusCode);

        await using var db = CreateFreshDbContext();
        Assert.Equal(4, await db.Borrowings.AsNoTracking().CountAsync()); // Still only the 4 seeded borrowings
        Assert.True((await db.Equipment.AsNoTracking().FirstAsync(e => e.Id == e2.Id)).IsAvailable);
        Assert.True((await db.Equipment.AsNoTracking().FirstAsync(e => e.Id == e6.Id)).IsAvailable);
    }

    // ==================== T06: Histories, Search, Filter & Sort ====================
    [Fact]
    public async Task T06_Histories_Search_Filters_And_Sorting()
    {
        await ResetDatasetAsync();

        var searchAda = await _client.GetFromJsonAsync<List<BorrowingDto>>("/api/v1/borrowings?search=aDa", _jsonOptions);
        Assert.Equal(2, searchAda!.Count);

        var searchNum = await _client.GetFromJsonAsync<List<BorrowingDto>>("/api/v1/borrowings?search=st-300", _jsonOptions);
        Assert.Equal(2, searchNum!.Count);

        var searchEq = await _client.GetFromJsonAsync<List<BorrowingDto>>("/api/v1/borrowings?search=Projector", _jsonOptions);
        Assert.Single(searchEq!);

        var activeOnly = await _client.GetFromJsonAsync<List<BorrowingDto>>("/api/v1/borrowings?status=Active", _jsonOptions);
        Assert.Equal(3, activeOnly!.Count);

        var returnedOnly = await _client.GetFromJsonAsync<List<BorrowingDto>>("/api/v1/borrowings?status=Returned", _jsonOptions);
        Assert.Single(returnedOnly!);

        var sortedDesc = await _client.GetFromJsonAsync<List<BorrowingDto>>("/api/v1/borrowings?sort=expectedReturnDate&direction=desc", _jsonOptions);
        Assert.Equal(4, sortedDesc!.Count);
        Assert.True(string.CompareOrdinal(sortedDesc[0].ExpectedReturnDate, sortedDesc[^1].ExpectedReturnDate) >= 0);

        var noMatch = await _client.GetFromJsonAsync<List<BorrowingDto>>("/api/v1/borrowings?search=NoSuchTerm", _jsonOptions);
        Assert.Empty(noMatch!);

        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/api/v1/borrowings?status=InvalidStatus")).StatusCode);
    }

    // ==================== T07: Desktop BorrowingApiClient HTTP Integration ====================
    [Fact]
    public async Task T07_DesktopApiClient_HttpIntegration_And_Refresh()
    {
        await ResetDatasetAsync();

        var apiClient = new BorrowingApiClient(_client);
        var eqResult = await apiClient.GetEquipmentAsync();
        Assert.True(eqResult.Success);
        Assert.Equal(7, eqResult.Data!.Count);

        // Register via Desktop API client
        var createResult = await apiClient.CreateStudentAsync("ST-777", "Desktop Client User", "desktop@campus.edu");
        Assert.True(createResult.Success);

        // Independent HTTP update outside Desktop client
        var updateResp = await _client.PutAsJsonAsync($"/api/v1/students/{createResult.Data!.Id}",
            new { studentNumber = "ST-777", fullName = "Updated Outside Desktop", contact = (string?)null });
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        // Desktop client refreshes and sees updated data
        var refreshed = await apiClient.GetStudentAsync(createResult.Data.Id);
        Assert.True(refreshed.Success);
        Assert.Equal("Updated Outside Desktop", refreshed.Data!.FullName);
    }

    // ==================== T08: Unreachable API vs Server 500 Distinction ====================
    [Fact]
    public async Task T08_Distinguish_UnreachableApi_From_Server500()
    {
        // 1. Unreachable API (closed port -> no HTTP response, IsConnectionError = true)
        using var deadHttp = new HttpClient { BaseAddress = new Uri("http://localhost:59999/") };
        var deadClient = new BorrowingApiClient(deadHttp);
        var unreachableResult = await deadClient.GetEquipmentAsync();
        Assert.False(unreachableResult.Success);
        Assert.True(unreachableResult.IsConnectionError);
        Assert.False(unreachableResult.IsServerError);
        Assert.Null(unreachableResult.StatusCode);

        // 2. Reachable API returning HTTP 500 (invalid DB connection -> IsServerError = true, IsConnectionError = false, safe error body)
        using var brokenDbFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:DefaultConnection",
                "Host=localhost;Port=59998;Database=nonexistent_db;Username=baduser;Password=secret_password_123");
        });
        var brokenHttp = brokenDbFactory.CreateClient();
        var brokenClient = new BorrowingApiClient(brokenHttp);
        var serverErrResult = await brokenClient.GetEquipmentAsync();

        Assert.False(serverErrResult.Success);
        Assert.False(serverErrResult.IsConnectionError);
        Assert.True(serverErrResult.IsServerError);
        Assert.Equal(500, serverErrResult.StatusCode);
        Assert.DoesNotContain("secret_password_123", serverErrResult.Message);
    }
}
