# Consolidated Acceptance Test Execution & Evidence Record (T01–T08)

**Environment:** Windows 11, .NET 10.0.12, ASP.NET Core Web API (`http://localhost:5050`), PostgreSQL 18 (`equipment_borrowing_lab5`), Avalonia 12.1.2 Desktop HTTP Client  
**Execution Method:** Automated xUnit + `WebApplicationFactory<Program>` + `BorrowingApiClient` + Fresh `EquipmentBorrowingDbContext` PostgreSQL Verification (`tests/EquipmentBorrowing.AcceptanceTests/AcceptanceTests_T01_to_T08.cs`)  
**Controlled Dataset:** Section 3 Dataset (S1–S4, E1–E7, 4 initial borrowings) restored via `POST /api/v1/dev/reset-database` before each test.

---

## T01 — Independent API Reads & OpenAPI Contract {#t01}

| Field | Record |
| :--- | :--- |
| **Test ID / date / environment** | `T01` / 2026-11-26 / .NET 10 + PostgreSQL 18 (`equipment_borrowing_lab5`) |
| **Expected result** | `200` arrays/objects match seed; `?available=true` excludes E1/E4/E5 (returns 4 items); empty history `[]`; missing IDs & bad route `404`; unsupported method `405`; malformed boolean `400`; `/openapi/v1.json` describes all 16 endpoints. |
| **Observed result** | `GET /api/v1/equipment` returned 7 items; `?available=true` returned 4 items (`EQ-002`, `EQ-003`, `EQ-006`, `EQ-007`); `GET /api/v1/students` returned 4 students; S1 history returned 2 records; S4 history returned `[]`; unknown IDs & `/api/v1/nonexistent` returned `404` with `{ "code": "NOT_FOUND" }`; `DELETE /api/v1/students/{id}` returned `405`; `?available=notabool` returned `400`; `/openapi/v1.json` returned `200` (36,263 bytes). |
| **Pass / fail** | **Pass** |
| **Issue / diagnosis** | None. |
| **Correction** | N/A |
| **Retest outcome** | N/A |
| **Evidence reference** | `AcceptanceTests_T01_to_T08.T01_IndependentApiReads_And_OpenApiContract` (Passed in 2s); exported schema at [docs/openapi.json](openapi.json). |

---

## T02 — Student Management, Uniqueness & Eligibility {#t02}

| Field | Record |
| :--- | :--- |
| **Test ID / date / environment** | `T02` / 2026-11-26 / .NET 10 + PostgreSQL 18 (`equipment_borrowing_lab5`) |
| **Expected result** | `POST ST-500` returns `201` + `Location`; `PUT` returns `200`; blank name returns `400`; duplicate `' st-100 '` returns `409`; restricting S1 preserves active loan and allows return (`200`), blocks new issue (`409`), permitting S1 allows new issue (`201`); repeat eligibility returns `200`. |
| **Observed result** | **Initial Run:** Failed on duplicate `' st-100 '` check — `POST /api/v1/students` returned `400 BadRequest` instead of `409 Conflict`.<br>**After Fix:** All steps matched expected HTTP statuses and fresh PostgreSQL read confirmed `ST-500` (`Elena M. Reyes`) persisted. |
| **Pass / fail** | Initial: **Fail** -> Retest: **Pass** |
| **Issue / diagnosis** | `RegisterStudentService` returns `"Student number '...' is already registered."`, whereas `StudentsController.Create` checked `Contains("already in use")`, causing duplicate rejections to fall through to `400 BadRequest`. |
| **Correction** | Updated `StudentsController.Create` (`src/EquipmentBorrowing.Api/Controllers/StudentsController.cs`) to match `Contains("already", StringComparison.OrdinalIgnoreCase)` and return `409 Conflict`. |
| **Retest outcome** | **Pass** (78 ms) |
| **Evidence reference** | `AcceptanceTests_T01_to_T08.T02_StudentManagement_Uniqueness_And_Eligibility` + fresh `EquipmentBorrowingDbContext` query verifying `ST-500`. |

---

## T03 — Equipment Management & Protected Transaction Fields {#t03}

| Field | Record |
| :--- | :--- |
| **Test ID / date / environment** | `T03` / 2026-11-26 / .NET 10 + PostgreSQL 18 (`equipment_borrowing_lab5`) |
| **Expected result** | `POST EQ-008` returns `201` + `Location` + `isAvailable=true`; `PUT` updates descriptive fields (`200`); `PUT E1` preserves `isAvailable=false`; blank name returns `400`; duplicate `' eq-001 '` returns `409`; passing `isAvailable` in `PUT` returns `400`. |
| **Observed result** | **Initial Run:** Failed on duplicate `' eq-001 '` check — `POST /api/v1/equipment` returned `400 BadRequest` instead of `409 Conflict`.<br>**After Fix:** `EQ-008` created & updated; `E1` remained `isAvailable=false` after descriptive edit; `isAvailable` in `PUT` JSON body rejected with `400 PROTECT_OR_UNKNOWN_FIELD`; duplicate `' eq-001 '` returned `409`. |
| **Pass / fail** | Initial: **Fail** -> Retest: **Pass** |
| **Issue / diagnosis** | `RegisterEquipmentService` returns `"Equipment with identifier '...' already exists."`, whereas `EquipmentController.Create` checked `Contains("already in use")`. |
| **Correction** | Updated `EquipmentController.Create` (`src/EquipmentBorrowing.Api/Controllers/EquipmentController.cs`) to match `Contains("already", StringComparison.OrdinalIgnoreCase)` and return `409 Conflict`. |
| **Retest outcome** | **Pass** (64 ms) |
| **Evidence reference** | `AcceptanceTests_T01_to_T08.T03_EquipmentManagement_And_ProtectedFields`. |

---

## T04 — Single Borrowing, Return, Validation & Persistence {#t04}

| Field | Record |
| :--- | :--- |
| **Test ID / date / environment** | `T04` / 2026-11-26 / .NET 10 + PostgreSQL 18 (`equipment_borrowing_lab5`) |
| **Expected result** | `POST S4/E2` returns `201` + `Location`; `GET` returns `200`; ineligible S2 (`409`), unavailable E1 (`409`), missing ID (`404`), invalid date (`400`); return returns `200` with `actualReturnDate`; repeat return returns `409`; E2 becomes `isAvailable=true` in PostgreSQL. |
| **Observed result** | All HTTP statuses (`201`, `200`, `409`, `404`, `400`, `200`, `409`) matched expectations; fresh `EquipmentBorrowingDbContext` query confirmed `E2` (`EQ-002`) returned to `IsAvailable = true`. |
| **Pass / fail** | **Pass** |
| **Issue / diagnosis** | None. |
| **Correction** | N/A |
| **Retest outcome** | N/A |
| **Evidence reference** | `AcceptanceTests_T01_to_T08.T04_SingleBorrowing_And_Return_Persistence` (Passed in 151 ms). |

---

## T05 — Multi-Item Checkout, Limit Boundary & Atomic Rollback {#t05}

| Field | Record |
| :--- | :--- |
| **Test ID / date / environment** | `T05` / 2026-11-26 / .NET 10 + PostgreSQL 18 (`equipment_borrowing_lab5`) |
| **Expected result** | S4 E2+E6 returns `201`; 2a (S3+E2 = 3) `201`; 2b (S1+E2/E6 = 3) `201`; 2c (S3+E2/E6 = 4 > 3) `409`; duplicates/1-item/invalid-date `400`; E1+E2/S2 `409`; missing ID `404`; mid-transaction fault seam (`?simulateFault=true`) returns `500` and leaves **zero** partial writes in PostgreSQL. |
| **Observed result** | All boundary and validation statuses matched (`201`, `409`, `400`, `404`). On `?simulateFault=true`, API returned `500` (`SERVER_ERROR`); fresh PostgreSQL query confirmed `Borrowings` row count remained `4` (unchanged from seed) and both `E2` and `E6` remained `IsAvailable = true`. |
| **Pass / fail** | **Pass** |
| **Issue / diagnosis** | None. |
| **Correction** | N/A |
| **Retest outcome** | N/A |
| **Evidence reference** | `AcceptanceTests_T01_to_T08.T05_MultiItemCheckout_Limit_And_AtomicRollback` (Passed in 216 ms); fault seam at `CheckOutMultipleEquipmentService.cs:132` & `BorrowingsController.cs:148`. |

---

## T06 — Histories, Search, Filters, Sorting & Empty Results {#t06}

| Field | Record |
| :--- | :--- |
| **Test ID / date / environment** | `T06` / 2026-11-26 / .NET 10 + PostgreSQL 18 (`equipment_borrowing_lab5`) |
| **Expected result** | Mixed-case partial search (`aDa`, `st-300`, `Projector`) returns exact matches; `status=Active` returns 3; `status=Returned` returns 1; `sort=expectedReturnDate&direction=desc` orders descending with ID tie-break; no match returns `[]`; `status=InvalidStatus` returns `400`. |
| **Observed result** | All query combinations returned exact expected record counts and orderings; `NoSuchTerm` returned `[]`; `InvalidStatus` returned `400`. |
| **Pass / fail** | **Pass** |
| **Issue / diagnosis** | None. |
| **Correction** | N/A |
| **Retest outcome** | N/A |
| **Evidence reference** | `AcceptanceTests_T01_to_T08.T06_Histories_Search_Filters_And_Sorting` (Passed in 74 ms). |

---

## T07 — Avalonia HTTP Client Integration & Refresh {#t07}

| Field | Record |
| :--- | :--- |
| **Test ID / date / environment** | `T07` / 2026-11-26 / .NET 10 + `BorrowingApiClient` + `EquipmentBorrowing.Desktop` |
| **Expected result** | Desktop uses `BorrowingApiClient` over HTTP with zero direct DB references; mutations via `BorrowingApiClient` persist through API; independent external HTTP updates are reflected upon Desktop refresh. |
| **Observed result** | Verified `EquipmentBorrowing.Desktop.csproj` has zero references to `Infrastructure`, `EF Core`, or `Npgsql`. `BorrowingApiClient.CreateStudentAsync("ST-777", ...)` persisted via API; external `PUT /api/v1/students/{id}` updated name to `"Updated Outside Desktop"`; `BorrowingApiClient.GetStudentAsync` reflected the updated name immediately. |
| **Pass / fail** | **Pass** |
| **Issue / diagnosis** | None. |
| **Correction** | N/A |
| **Retest outcome** | N/A |
| **Evidence reference** | `AcceptanceTests_T01_to_T08.T07_DesktopApiClient_HttpIntegration_And_Refresh` (Passed in 56 ms); `src/EquipmentBorrowing.Desktop/EquipmentBorrowing.Desktop.csproj`. |

---

## T08 — Unreachable API vs Reachable API / Database Error {#t08}

| Field | Record |
| :--- | :--- |
| **Test ID / date / environment** | `T08` / 2026-11-26 / .NET 10 + `BorrowingApiClient` + Disposable Invalid DB Config |
| **Expected result** | Unreachable API (closed port) produces **no HTTP status** (`StatusCode == null`, `IsConnectionError == true`); reachable API with invalid PostgreSQL connection returns `500` (`StatusCode == 500`, `IsServerError == true`) with safe error message containing **no** credentials or stack trace. |
| **Observed result** | Closed port `59999` produced `IsConnectionError = true`, `IsServerError = false`, `StatusCode = null`. Invalid DB connection string (`Password=secret_password_123`) produced `StatusCode = 500`, `IsServerError = true`, `IsConnectionError = false`, and safe message without exposing `"secret_password_123"`. |
| **Pass / fail** | **Pass** |
| **Issue / diagnosis** | None. |
| **Correction** | N/A |
| **Retest outcome** | N/A |
| **Evidence reference** | `AcceptanceTests_T01_to_T08.T08_Distinguish_UnreachableApi_From_Server500` (Passed). |
