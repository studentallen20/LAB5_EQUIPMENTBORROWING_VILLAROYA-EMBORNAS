using System.Text.Json;
using EquipmentBorrowing.Api.Dtos;
using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Application.Services;
using EquipmentBorrowing.Domain;
using Microsoft.AspNetCore.Mvc;

namespace EquipmentBorrowing.Api.Controllers;

[ApiController]
[Route("api/v1/equipment")]
public class EquipmentController : ControllerBase
{
    private readonly IEquipmentRepository _equipmentRepo;
    private readonly RegisterEquipmentService _registerService;
    private readonly UpdateEquipmentService _updateService;
    private readonly GetAllEquipmentService _getAllService;
    private readonly GetAvailableEquipmentService _getAvailableService;

    public EquipmentController(
        IEquipmentRepository equipmentRepo,
        RegisterEquipmentService registerService,
        UpdateEquipmentService updateService,
        GetAllEquipmentService getAllService,
        GetAvailableEquipmentService getAvailableService)
    {
        _equipmentRepo = equipmentRepo;
        _registerService = registerService;
        _updateService = updateService;
        _getAllService = getAllService;
        _getAvailableService = getAvailableService;
    }

    // API-01: GET /api/v1/equipment?available=true
    [HttpGet]
    [ProducesResponseType(typeof(List<EquipmentResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetAll([FromQuery] string? available, CancellationToken ct)
    {
        bool onlyAvailable = false;
        if (available != null)
        {
            if (!bool.TryParse(available, out onlyAvailable))
                return BadRequest(new ErrorResponse("VALIDATION_ERROR", $"Malformed boolean value for 'available': '{available}'. Use 'true' or 'false'."));
        }

        IReadOnlyList<Equipment> equipment = onlyAvailable
            ? await _getAvailableService.ExecuteAsync(ct)
            : await _getAllService.ExecuteAsync(ct);

        var response = equipment.Select(MapToResponse).ToList();
        return Ok(response);
    }

    // API-07: GET /api/v1/equipment/{id}
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(EquipmentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var equipment = await _equipmentRepo.GetByIdAsync(id, ct);
        if (equipment == null)
            return NotFound(new ErrorResponse("NOT_FOUND", $"Equipment with ID {id} was not found."));

        return Ok(MapToResponse(equipment));
    }

    // API-08: POST /api/v1/equipment
    [HttpPost]
    [ProducesResponseType(typeof(EquipmentResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateEquipmentRequest request, CancellationToken ct)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.EquipmentCode) || string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", "Equipment code and name are required."));

        var result = await _registerService.ExecuteAsync(request.EquipmentCode, request.Name, request.Description, ct);

        if (!result.Success)
        {
            if (result.Message.Contains("already", StringComparison.OrdinalIgnoreCase))
                return Conflict(new ErrorResponse("DUPLICATE", result.Message));
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", result.Message));
        }

        var response = MapToResponse(result.Data!);
        return CreatedAtAction(nameof(GetById), new { id = result.Data!.Id }, response);
    }

    // API-09: PUT /api/v1/equipment/{id}
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(EquipmentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(int id, [FromBody] JsonElement body, CancellationToken ct)
    {
        if (body.ValueKind != JsonValueKind.Object)
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", "Request body must be a JSON object."));

        // Reject protected or unknown fields (BR-07, API-09)
        var allowedFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "equipmentCode", "name", "description" };
        foreach (var prop in body.EnumerateObject())
        {
            if (!allowedFields.Contains(prop.Name))
            {
                return BadRequest(new ErrorResponse("PROTECTED_OR_UNKNOWN_FIELD",
                    $"Field '{prop.Name}' is protected or unsupported in equipment updates."));
            }
        }

        var request = body.Deserialize<UpdateEquipmentRequest>(new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (request == null || string.IsNullOrWhiteSpace(request.EquipmentCode) || string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new ErrorResponse("VALIDATION_ERROR", "Equipment code and name are required."));

        var result = await _updateService.ExecuteAsync(id, request.EquipmentCode, request.Name, request.Description, ct);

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

    private static EquipmentResponse MapToResponse(Equipment e) => new(
        e.Id,
        e.Identifier,
        e.Name,
        e.Description,
        e.IsAvailable);
}
