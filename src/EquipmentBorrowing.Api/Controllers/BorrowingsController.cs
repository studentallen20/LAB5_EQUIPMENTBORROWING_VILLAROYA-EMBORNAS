using EquipmentBorrowing.Api.Dtos;
using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Application.Models;
using EquipmentBorrowing.Application.Services;
using EquipmentBorrowing.Domain;
using Microsoft.AspNetCore.Mvc;

namespace EquipmentBorrowing.Api.Controllers;

[ApiController]
[Route("api/v1")]
public class BorrowingsController : ControllerBase
{
    private readonly IBorrowingRepository _borrowingRepo;
    private readonly IStudentRepository _studentRepo;
    private readonly IEquipmentRepository _equipmentRepo;
    private readonly BorrowEquipmentService _borrowService;
    private readonly CheckOutMultipleEquipmentService _multiCheckoutService;
    private readonly ReturnEquipmentService _returnService;
    private readonly GetStudentBorrowingHistoryService _studentHistoryService;
    private readonly GetEquipmentBorrowingHistoryService _equipmentHistoryService;
    private readonly SearchBorrowingsService _searchService;

    public BorrowingsController(
        IBorrowingRepository borrowingRepo,
        IStudentRepository studentRepo,
        IEquipmentRepository equipmentRepo,
        BorrowEquipmentService borrowService,
        CheckOutMultipleEquipmentService multiCheckoutService,
        ReturnEquipmentService returnService,
        GetStudentBorrowingHistoryService studentHistoryService,
        GetEquipmentBorrowingHistoryService equipmentHistoryService,
        SearchBorrowingsService searchService)
    {
        _borrowingRepo = borrowingRepo;
        _studentRepo = studentRepo;
        _equipmentRepo = equipmentRepo;
        _borrowService = borrowService;
        _multiCheckoutService = multiCheckoutService;
        _returnService = returnService;
        _studentHistoryService = studentHistoryService;
        _equipmentHistoryService = equipmentHistoryService;
        _searchService = searchService;
    }

    // API-10: POST /api/v1/borrowings
    [HttpPost("borrowings")]
    [ProducesResponseType(typeof(BorrowingResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateBorrowing([FromBody] CreateBorrowingRequest request, CancellationToken ct)
    {
        if (request == null)
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", "Request body is required."));

        if (!DateOnly.TryParseExact(request.ExpectedReturnDate, "yyyy-MM-dd", out var dueDate))
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", "Expected return date must be in YYYY-MM-DD format."));

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (dueDate <= today)
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", "Expected return date must be later than today."));

        var student = await _studentRepo.GetByIdAsync(request.StudentId, ct);
        if (student == null)
            return NotFound(new ErrorResponse("NOT_FOUND", $"Student with ID {request.StudentId} was not found."));

        var equipment = await _equipmentRepo.GetByIdAsync(request.EquipmentId, ct);
        if (equipment == null)
            return NotFound(new ErrorResponse("NOT_FOUND", $"Equipment with ID {request.EquipmentId} was not found."));

        var dueDateUtc = dueDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var result = await _borrowService.ExecuteAsync(request.StudentId, request.EquipmentId, dueDateUtc, ct);

        if (!result.Success)
        {
            if (result.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
                return NotFound(new ErrorResponse("NOT_FOUND", result.Message));
            if (result.Message.Contains("not eligible", StringComparison.OrdinalIgnoreCase)
                || result.Message.Contains("restricted", StringComparison.OrdinalIgnoreCase)
                || result.Message.Contains("limit", StringComparison.OrdinalIgnoreCase)
                || result.Message.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
                || result.Message.Contains("already", StringComparison.OrdinalIgnoreCase))
                return Conflict(new ErrorResponse("BUSINESS_RULE_VIOLATION", result.Message));
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", result.Message));
        }

        var borrowing = result.Borrowing!;
        student = await _studentRepo.GetByIdAsync(borrowing.StudentId, ct);
        equipment = await _equipmentRepo.GetByIdAsync(borrowing.EquipmentId, ct);
        var resp = MapBorrowingToResponse(borrowing, student!, equipment!);
        return CreatedAtAction(nameof(GetBorrowingById), new { id = borrowing.Id }, resp);
    }

    // API-11: POST /api/v1/checkout-requests
    [HttpPost("checkout-requests")]
    [ProducesResponseType(typeof(MultiItemCheckoutResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> MultiItemCheckout(
        [FromBody] MultiItemCheckoutRequest request,
        [FromQuery] bool simulateFault = false,
        CancellationToken ct = default)
    {
        if (request == null)
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", "Request body is required."));

        if (request.EquipmentIds == null || request.EquipmentIds.Count < 2)
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", "Multi-item checkout requires at least 2 equipment items."));

        if (request.EquipmentIds.Distinct().Count() != request.EquipmentIds.Count)
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", "Duplicate equipment IDs are not allowed."));

        if (!DateOnly.TryParseExact(request.ExpectedReturnDate, "yyyy-MM-dd", out var dueDate))
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", "Expected return date must be in YYYY-MM-DD format."));

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (dueDate <= today)
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", "Expected return date must be later than today."));

        var student = await _studentRepo.GetByIdAsync(request.StudentId, ct);
        if (student == null)
            return NotFound(new ErrorResponse("NOT_FOUND", $"Student with ID {request.StudentId} was not found."));

        foreach (var eqId in request.EquipmentIds)
        {
            var eq = await _equipmentRepo.GetByIdAsync(eqId, ct);
            if (eq == null)
                return NotFound(new ErrorResponse("NOT_FOUND", $"Equipment with ID {eqId} was not found."));
        }

        bool triggerFault = simulateFault ||
            (Request.Headers.TryGetValue("X-Simulate-Fault", out var headerVal) &&
             bool.TryParse(headerVal, out var hBool) && hBool);

        var dueDateUtc = dueDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var result = await _multiCheckoutService.ExecuteAsync(
            request.StudentId, request.EquipmentIds, dueDateUtc, triggerFault, ct);

        if (!result.Success)
        {
            if (triggerFault && result.Message.Contains("Simulated mid-transaction failure", StringComparison.OrdinalIgnoreCase))
            {
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new ErrorResponse("SERVER_ERROR", "Simulated mid-transaction failure occurred. All partial writes were rolled back."));
            }

            if (result.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
                return NotFound(new ErrorResponse("NOT_FOUND", result.Message));
            if (result.Message.Contains("not eligible", StringComparison.OrdinalIgnoreCase)
                || result.Message.Contains("ineligible", StringComparison.OrdinalIgnoreCase)
                || result.Message.Contains("restricted", StringComparison.OrdinalIgnoreCase)
                || result.Message.Contains("limit", StringComparison.OrdinalIgnoreCase)
                || result.Message.Contains("exceeded", StringComparison.OrdinalIgnoreCase)
                || result.Message.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
                || result.Message.Contains("already", StringComparison.OrdinalIgnoreCase)
                || result.Errors.Any(e => e.Contains("unavailable", StringComparison.OrdinalIgnoreCase) || e.Contains("already", StringComparison.OrdinalIgnoreCase)))
                return Conflict(new ErrorResponse("BUSINESS_RULE_VIOLATION", string.Join(" | ", result.Errors.Prepend(result.Message))));
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", string.Join(" | ", result.Errors.Prepend(result.Message))));
        }

        var borrowingResponses = new List<BorrowingResponse>();
        foreach (var borrowing in result.Borrowings)
        {
            var eq = await _equipmentRepo.GetByIdAsync(borrowing.EquipmentId, ct);
            borrowingResponses.Add(MapBorrowingToResponse(borrowing, student, eq!));
        }

        return StatusCode(StatusCodes.Status201Created, new MultiItemCheckoutResponse(borrowingResponses));
    }

    // API-12: POST /api/v1/borrowings/{id}/return
    [HttpPost("borrowings/{id:int}/return")]
    [ProducesResponseType(typeof(BorrowingResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReturnBorrowing(int id, CancellationToken ct)
    {
        var result = await _returnService.ExecuteAsync(id, ct);

        if (!result.Success)
        {
            if (result.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
                return NotFound(new ErrorResponse("NOT_FOUND", result.Message));
            if (result.Message.Contains("already been returned", StringComparison.OrdinalIgnoreCase)
                || result.Message.Contains("already returned", StringComparison.OrdinalIgnoreCase))
                return Conflict(new ErrorResponse("ALREADY_RETURNED", result.Message));
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", result.Message));
        }

        var borrowing = result.Borrowing!;
        var student = await _studentRepo.GetByIdAsync(borrowing.StudentId, ct);
        var equipment = await _equipmentRepo.GetByIdAsync(borrowing.EquipmentId, ct);
        return Ok(MapBorrowingToResponse(borrowing, student!, equipment!));
    }

    // API-13: GET /api/v1/borrowings/{id}
    [HttpGet("borrowings/{id:int}")]
    [ProducesResponseType(typeof(BorrowingResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetBorrowingById(int id, CancellationToken ct)
    {
        var borrowing = await _borrowingRepo.GetByIdAsync(id, ct);
        if (borrowing == null)
            return NotFound(new ErrorResponse("NOT_FOUND", $"Borrowing with ID {id} was not found."));

        var student = await _studentRepo.GetByIdAsync(borrowing.StudentId, ct);
        var equipment = await _equipmentRepo.GetByIdAsync(borrowing.EquipmentId, ct);
        return Ok(MapBorrowingToResponse(borrowing, student!, equipment!));
    }

    // API-14: GET /api/v1/borrowings?search=...&status=Active|Returned|All&sort=borrowedDate|expectedReturnDate&direction=asc|desc
    [HttpGet("borrowings")]
    [ProducesResponseType(typeof(List<BorrowingResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SearchBorrowings(
        [FromQuery] string? search,
        [FromQuery] string? status,
        [FromQuery] string? sort,
        [FromQuery] string? direction,
        CancellationToken ct)
    {
        BorrowingStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            if (Enum.TryParse<BorrowingStatus>(status, true, out var parsed))
                statusFilter = parsed;
            else
                return BadRequest(new ErrorResponse("VALIDATION_ERROR", $"Unsupported status filter: '{status}'. Use 'Active', 'Returned', or 'All'."));
        }

        string sortBy = "borrowDate";
        if (!string.IsNullOrWhiteSpace(sort))
        {
            sortBy = sort.ToLowerInvariant() switch
            {
                "borroweddate" => "borrowDate",
                "expectedreturndate" => "dueDate",
                _ => string.Empty
            };
            if (string.IsNullOrEmpty(sortBy))
                return BadRequest(new ErrorResponse("VALIDATION_ERROR", $"Unsupported sort field: '{sort}'. Use 'borrowedDate' or 'expectedReturnDate'."));
        }

        bool ascending = true;
        if (!string.IsNullOrWhiteSpace(direction))
        {
            if (direction.Equals("asc", StringComparison.OrdinalIgnoreCase))
                ascending = true;
            else if (direction.Equals("desc", StringComparison.OrdinalIgnoreCase))
                ascending = false;
            else
                return BadRequest(new ErrorResponse("VALIDATION_ERROR", $"Unsupported direction: '{direction}'. Use 'asc' or 'desc'."));
        }

        var dtos = await _searchService.ExecuteAsync(search, statusFilter, sortBy, ascending, ct);
        var response = dtos.Select(MapDtoToResponse).ToList();
        return Ok(response);
    }

    // API-15: GET /api/v1/students/{id}/borrowings
    [HttpGet("students/{id:int}/borrowings")]
    [ProducesResponseType(typeof(List<BorrowingResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetStudentBorrowings(int id, CancellationToken ct)
    {
        var student = await _studentRepo.GetByIdAsync(id, ct);
        if (student == null)
            return NotFound(new ErrorResponse("NOT_FOUND", $"Student with ID {id} was not found."));

        var result = await _studentHistoryService.ExecuteAsync(id, ct);
        if (!result.Success)
            return NotFound(new ErrorResponse("NOT_FOUND", result.Message));

        var response = result.Data!.Select(MapDtoToResponse).ToList();
        return Ok(response);
    }

    // API-16: GET /api/v1/equipment/{id}/borrowings
    [HttpGet("equipment/{id:int}/borrowings")]
    [ProducesResponseType(typeof(List<BorrowingResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetEquipmentBorrowings(int id, CancellationToken ct)
    {
        var equipment = await _equipmentRepo.GetByIdAsync(id, ct);
        if (equipment == null)
            return NotFound(new ErrorResponse("NOT_FOUND", $"Equipment with ID {id} was not found."));

        var result = await _equipmentHistoryService.ExecuteAsync(id, ct);
        if (!result.Success)
            return NotFound(new ErrorResponse("NOT_FOUND", result.Message));

        var response = result.Data!.Select(MapDtoToResponse).ToList();
        return Ok(response);
    }

    // ==================== Mapping Helpers ====================

    private static BorrowingResponse MapBorrowingToResponse(Borrowing b, Student s, Equipment e) => new(
        b.Id,
        s.Id,
        s.StudentNumber,
        s.Name,
        e.Id,
        e.Identifier,
        e.Name,
        b.BorrowDate.ToString("yyyy-MM-dd"),
        b.DueDate.ToString("yyyy-MM-dd"),
        b.ReturnDate?.ToString("yyyy-MM-dd"),
        b.Status.ToString());

    private static BorrowingResponse MapDtoToResponse(BorrowingDetailDto d) => new(
        d.Id,
        d.StudentId,
        d.StudentNumber,
        d.StudentName,
        d.EquipmentId,
        d.EquipmentIdentifier,
        d.EquipmentName,
        d.BorrowDate.ToString("yyyy-MM-dd"),
        d.DueDate.ToString("yyyy-MM-dd"),
        d.ReturnDate?.ToString("yyyy-MM-dd"),
        d.Status.ToString());
}
