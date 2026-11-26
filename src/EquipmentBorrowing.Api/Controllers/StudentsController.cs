using EquipmentBorrowing.Api.Dtos;
using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Application.Services;
using EquipmentBorrowing.Domain;
using Microsoft.AspNetCore.Mvc;

namespace EquipmentBorrowing.Api.Controllers;

[ApiController]
[Route("api/v1/students")]
public class StudentsController : ControllerBase
{
    private readonly IStudentRepository _studentRepo;
    private readonly RegisterStudentService _registerService;
    private readonly UpdateStudentService _updateService;
    private readonly ChangeStudentEligibilityService _eligibilityService;

    public StudentsController(
        IStudentRepository studentRepo,
        RegisterStudentService registerService,
        UpdateStudentService updateService,
        ChangeStudentEligibilityService eligibilityService)
    {
        _studentRepo = studentRepo;
        _registerService = registerService;
        _updateService = updateService;
        _eligibilityService = eligibilityService;
    }

    // API-02: GET /api/v1/students?search=...
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? search, CancellationToken ct)
    {
        var students = await _studentRepo.GetAllAsync(ct);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            students = students.Where(s =>
                s.StudentNumber.ToUpperInvariant().Contains(term) ||
                s.Name.ToUpperInvariant().Contains(term))
                .ToList();
        }

        var response = students.Select(MapToResponse).ToList();
        return Ok(response);
    }

    // API-03: GET /api/v1/students/{id}
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var student = await _studentRepo.GetByIdAsync(id, ct);
        if (student == null)
            return NotFound(new ErrorResponse("NOT_FOUND", $"Student with ID {id} was not found."));

        return Ok(MapToResponse(student));
    }

    // API-04: POST /api/v1/students
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateStudentRequest request, CancellationToken ct)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.StudentNumber) || string.IsNullOrWhiteSpace(request.FullName))
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", "Student number and full name are required."));

        var result = await _registerService.ExecuteAsync(request.StudentNumber, request.FullName, request.Contact, ct);

        if (!result.Success)
        {
            if (result.Message.Contains("already", StringComparison.OrdinalIgnoreCase))
                return Conflict(new ErrorResponse("DUPLICATE", result.Message));
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", result.Message));
        }

        var response = MapToResponse(result.Data!);
        return CreatedAtAction(nameof(GetById), new { id = result.Data!.Id }, response);
    }

    // API-05: PUT /api/v1/students/{id}
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateStudentRequest request, CancellationToken ct)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.StudentNumber) || string.IsNullOrWhiteSpace(request.FullName))
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", "Student number and full name are required."));

        var result = await _updateService.ExecuteAsync(id, request.StudentNumber, request.FullName, request.Contact, ct);

        if (!result.Success)
        {
            if (result.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
                return NotFound(new ErrorResponse("NOT_FOUND", result.Message));
            if (result.Message.Contains("already in use", StringComparison.OrdinalIgnoreCase))
                return Conflict(new ErrorResponse("DUPLICATE", result.Message));
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", result.Message));
        }

        return Ok(MapToResponse(result.Data!));
    }

    // API-06: PATCH /api/v1/students/{id}/eligibility
    [HttpPatch("{id:int}/eligibility")]
    public async Task<IActionResult> ChangeEligibility(int id, [FromBody] ChangeEligibilityRequest request, CancellationToken ct)
    {
        var result = await _eligibilityService.ExecuteAsync(id, request.IsEligible, ct);

        if (!result.Success)
        {
            if (result.Message.Contains("not found", StringComparison.OrdinalIgnoreCase))
                return NotFound(new ErrorResponse("NOT_FOUND", result.Message));
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", result.Message));
        }

        return Ok(MapToResponse(result.Data!));
    }

    private static StudentResponse MapToResponse(Student s) => new(
        s.Id,
        s.StudentNumber,
        s.Name,
        s.ContactInfo,
        s.IsEligibleToBorrow);
}
