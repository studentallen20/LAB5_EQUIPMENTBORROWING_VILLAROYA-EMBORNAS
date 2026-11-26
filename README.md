# Campus Equipment Borrowing System — Laboratory Activity 5

**Course:** ITSD81 — Desktop Application Development  
**Activity:** Laboratory Activity 5 — API Integration and Acceptance Testing  
**Architecture:** 2-Tier Client-Server (ASP.NET Core 10 REST API + Avalonia 12.1.2 HTTP Desktop Client + PostgreSQL 18)

---

## 1. Architecture Overview

Lab 5 transitions the Lab 4 monolithic desktop application into a decoupled 2-tier architecture:

```
Avalonia View -> ViewModel -> BorrowingApiClient (HttpClient)
                                     |  (Async JSON over HTTP /api/v1)
                                     v
ASP.NET Core REST API (Controllers + GlobalExceptionMiddleware + OpenAPI)
                                     |
                                     v
Application Services -> Repository Abstractions -> EF Core 10 (Npgsql) -> PostgreSQL
```

- **Strict Client-Server Boundary**: `EquipmentBorrowing.Desktop` has **zero** references to `EquipmentBorrowing.Infrastructure`, `EquipmentBorrowing.Application`, `EquipmentBorrowing.Domain`, `EF Core`, `Npgsql`, or SQL. All application data is fetched and mutated asynchronously via `BorrowingApiClient`.
- **Dependency Injection & Lifetimes**: The API registers `EquipmentBorrowingDbContext`, repositories, `IUnitOfWork`, and all 14 application services as `Scoped` per HTTP request. The Desktop registers `BorrowingApiClient` (`HttpClient`) as a `Singleton` and ViewModels as `Transient`.
- **Failure Isolation (BR-18 / BR-19)**:
  - **Unreachable API** (`HttpRequestException` / timeout): No HTTP response; Desktop reports a connection failure distinctly.
  - **Server / Database Failure** (`500 Internal Server Error`): Caught by `GlobalExceptionMiddleware`, returning `{ "code": "SERVER_ERROR", "message": "..." }` without exposing credentials or stack traces.
  - **Commit Connection Loss**: Reported as an unknown outcome without automatic retry, prompting staff to refresh before retrying.
- **Atomic Multi-Item Checkout (UC-06 / API-11)**: Revalidates student eligibility, loan limit (max 3), availability, and date inside an explicit database transaction (`BeginTransactionAsync`). Any failure rolls back all writes completely.

---

## 2. Prerequisites & Secret-Free Configuration

- **.NET 10 SDK** (`10.0.x`)
- **PostgreSQL 18** running locally on port `5432`

### API Configuration
Edit `src/EquipmentBorrowing.Api/appsettings.json` (or set `ConnectionStrings__DefaultConnection`):
```json
{
  "Urls": "http://localhost:5050",
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=equipment_borrowing_lab5;Username=postgres;Password=YOUR_PASSWORD"
  }
}
```
> **Security Note:** Never commit production credentials or real passwords to Git.

### Desktop Configuration
Edit `src/EquipmentBorrowing.Desktop/appsettings.json` (or set `API_BASE_URL` environment variable):
```json
{
  "ApiSettings": {
    "BaseUrl": "http://localhost:5050"
  }
}
```

---

## 3. Database Migrations & Controlled Dataset Reset

### Apply Migrations
```powershell
dotnet ef database update --project src/EquipmentBorrowing.Infrastructure --startup-project src/EquipmentBorrowing.Api
```

### Seed / Reset Controlled Dataset (Section 3)
With the API running, invoke the development reset endpoint to restore the exact **S1–S4** students and **E1–E7** equipment dataset:
```powershell
Invoke-RestMethod -Method Post -Uri "http://localhost:5050/api/v1/dev/reset-database"
```

---

## 4. Running the API and Desktop Application Separately

1. **Start the REST API (Terminal 1):**
   ```powershell
   dotnet run --project src/EquipmentBorrowing.Api
   ```
   - API listens on `http://localhost:5050`
   - Machine-readable OpenAPI 3.x document: `http://localhost:5050/openapi/v1.json`

2. **Start the Avalonia Desktop Client (Terminal 2):**
   ```powershell
   dotnet run --project src/EquipmentBorrowing.Desktop
   ```

---

## 5. Endpoint Contract Summary (`/api/v1`)

| ID | Method & Route | Description |
| :--- | :--- | :--- |
| **API-01** | `GET /api/v1/equipment?available=true` | List all or only available equipment |
| **API-02** | `GET /api/v1/students?search=...` | List or search students by name/number |
| **API-03** | `GET /api/v1/students/{id}` | Get student by ID |
| **API-04** | `POST /api/v1/students` | Register student (`201` + `Location`) |
| **API-05** | `PUT /api/v1/students/{id}` | Update student info |
| **API-06** | `PATCH /api/v1/students/{id}/eligibility` | Permit or restrict student |
| **API-07** | `GET /api/v1/equipment/{id}` | Get equipment by ID |
| **API-08** | `POST /api/v1/equipment` | Register equipment (`201` + `Location`) |
| **API-09** | `PUT /api/v1/equipment/{id}` | Update equipment (rejects protected fields like `isAvailable`) |
| **API-10** | `POST /api/v1/borrowings` | Single-item borrowing (`201` + `Location`) |
| **API-11** | `POST /api/v1/checkout-requests` | Atomic multi-item checkout (`?simulateFault=true` test seam) |
| **API-12** | `POST /api/v1/borrowings/{id}/return` | Return active borrowing |
| **API-13** | `GET /api/v1/borrowings/{id}` | Get borrowing by ID |
| **API-14** | `GET /api/v1/borrowings?search=&status=&sort=&direction=` | Search, filter, and sort borrowings |
| **API-15** | `GET /api/v1/students/{id}/borrowings` | Student borrowing history |
| **API-16** | `GET /api/v1/equipment/{id}/borrowings` | Equipment borrowing history |

---

## 6. Running Tests & Documentation Artifacts

Run all 23 automated unit, integration, and acceptance tests (including **T01–T08**):
```powershell
dotnet test EquipmentBorrowing.sln
```

### Documentation Index
- **OpenAPI Specification**: [docs/openapi.json](docs/openapi.json)
- **Implementation Baseline Record**: [docs/baseline-record.md](docs/baseline-record.md)
- **API-to-Use-Case Traceability Matrix**: [docs/traceability-matrix.md](docs/traceability-matrix.md)
- **Consolidated T01–T08 Acceptance Evidence**: [docs/acceptance-evidence.md](docs/acceptance-evidence.md)
