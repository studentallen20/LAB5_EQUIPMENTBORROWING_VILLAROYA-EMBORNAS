namespace EquipmentBorrowing.Api.Dtos;

// ==================== Request DTOs ====================

public record CreateStudentRequest(string StudentNumber, string FullName, string? Contact);
public record UpdateStudentRequest(string StudentNumber, string FullName, string? Contact);
public record ChangeEligibilityRequest(bool IsEligible);

public record CreateEquipmentRequest(string EquipmentCode, string Name, string? Description);
public record UpdateEquipmentRequest(string EquipmentCode, string Name, string? Description);

public record CreateBorrowingRequest(int StudentId, int EquipmentId, string ExpectedReturnDate);
public record MultiItemCheckoutRequest(int StudentId, List<int> EquipmentIds, string ExpectedReturnDate);
public record ReturnRequest(); // empty body

// ==================== Response DTOs ====================

public record ErrorResponse(string Code, string Message);

public record StudentResponse(
    int Id,
    string StudentNumber,
    string FullName,
    string? Contact,
    bool IsEligible);

public record EquipmentResponse(
    int Id,
    string EquipmentCode,
    string Name,
    string? Description,
    bool IsAvailable);

public record BorrowingResponse(
    int Id,
    int StudentId,
    string StudentNumber,
    string StudentName,
    int EquipmentId,
    string EquipmentCode,
    string EquipmentName,
    string BorrowedDate,
    string ExpectedReturnDate,
    string? ActualReturnDate,
    string Status);

public record MultiItemCheckoutResponse(List<BorrowingResponse> Borrowings);
