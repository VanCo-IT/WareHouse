# Hồ sơ bàn giao dự án Commercial WMS

**Rà soát hồ sơ:** 2026-12-12 21:25 (UTC+07:00)
**Repository:** `D:\VanCo\A_Quản trị dự án\Kho`
**Git repository:** `VanCo-IT/WareHouse`
**Mục đích:** Điểm tiếp nhận công việc giữa các phiên AI. Đây là ghi chép trạng thái và bằng chứng, không thay thế yêu cầu Product Owner, code, migration hay dữ liệu SQL Server.

> Trước khi sửa code, xem `git status --short`. Worktree đang có nhiều thay đổi chưa commit, gồm các thay đổi nghiệp vụ quan trọng. Không reset, clean, revert hoặc ghi đè chúng.

## A. Tổng quan dự án

Commercial WMS là hệ thống quản lý kho thương mại, gồm ASP.NET Core Web API, React web client và SQL Server. Phạm vi hiện có trong source bao gồm:

- Danh mục sản phẩm, category, brand, supplier, manufacturer, unit, customer và dữ liệu tham chiếu.
- Quản lý kho và cấu trúc vị trí: Warehouse → Zone → Aisle → Rack → Shelf → Bin.
- Tài khoản Identity/JWT, quản trị nhân viên và phân công kho.
- Request và Notifications; điều chuyển kho liên quan theo quy trình Request.
- Nhập hàng (Purchase Order, Goods Receipt, check-in, QC, put-away).
- Tồn kho, lot/bin, reservation, adjustment, transfer.
- Sales/Outbound, ExternalDispatch, QC, số lượng xuất thực tế và giao hàng.
- Có API/UI một số báo cáo; các domain returns, payments, stock count và settings cần kiểm tra đầy đủ trước khi khẳng định hoàn thiện.

### Công nghệ

- .NET 10 / ASP.NET Core 10; `global.json` pin SDK `10.0.401`, `rollForward=latestPatch`. SDK được ghi nhận trong phiên gần nhất: `10.0.404`.
- EF Core SQL Server `10.0.12`; Fluent API, Code First migrations.
- Backend tests: xUnit 2 / VSTest, .NET 10; InMemory và SQLite được tham chiếu trong test project.
- Frontend: React 19, TypeScript 7, Vite 6, React Router 7, npm.
- SQL Server: mục tiêu duy nhất `WareHouse` trên `localhost\SQL2022`. `A` chỉ là nguồn tham khảo/ngoài phạm vi ghi.

### Cấu trúc quan trọng

```text
CommercialWms.Api/
  Controllers/       HTTP endpoints, authentication và authorization
  Contracts/         Request/response DTOs
  Data/
    CommercialWmsDbContext.cs
    Configurations/  EF Fluent API
    Migrations/      Migrations và ModelSnapshot
    Seeds/           Script dữ liệu mẫu (không tự chạy)
  Entities/          Entity/model
  Services/          Quy trình nghiệp vụ
  Program.cs         Cấu hình API, Identity, JWT, SQL Server
CommercialWms.Api.Tests/  Unit/service/controller tests
CommercialWms.Web/       React UI
docs/                    Business, API map, audit và kế hoạch
databaseA.sql             SQL tham chiếu tại root; không chạy để provision DB
README.md                 Setup và hướng dẫn phát triển
DATABASE_SETUP.md         Hướng dẫn database hiện có
```

Nguồn schema được nhắc trong yêu cầu ban đầu không nhất quán: có yêu cầu nhắc `docs/CommercialWMS_Database.sql`, sau đó là `docs/databaseA.sql`; repository hiện có `databaseA.sql` ở root. Dùng migration/EF model trong source để quản lý schema. Không chạy file SQL tham chiếu để tạo hoặc cập nhật database.

## B. Môi trường và lệnh

### Cấu hình

- Project API: `CommercialWms.Api\CommercialWms.Api.csproj`.
- Test project: `CommercialWms.Api.Tests\CommercialWms.Api.Tests.csproj`.
- Frontend: `CommercialWms.Web`.
- `appsettings.Example.json` hiện ghi `Server=localhost\\SQL2022;Database=WareHouse;...`; đây là cấu hình ví dụ không chứa credential. Cấu hình local/secrets phải được xác minh an toàn trước khi có thao tác kết nối.
- JWT signing key bắt buộc từ User Secrets/environment; không ghi key/mật khẩu vào Git. Admin bootstrap dùng key bí mật ngoài source và không có mật khẩu Admin mặc định trong code.
- Không tự động chạy migration, seed hay provisioning khi API khởi động. Provision demo login là command riêng, có xác nhận database và chỉ chạy khi được yêu cầu.

### Chạy / kiểm thử

Từ repository root:

```powershell
dotnet --version
dotnet restore .\CommercialWms.Api\CommercialWms.Api.csproj
dotnet build .\CommercialWms.Api\CommercialWms.Api.csproj
dotnet test .\CommercialWms.Api.Tests\CommercialWms.Api.Tests.csproj
```

Frontend, từ `CommercialWms.Web`:

```powershell
npm run dev
npm run build
npm run lint
```

API chạy local bằng:

```powershell
dotnet run --project .\CommercialWms.Api\CommercialWms.Api.csproj --launch-profile http
```

HTTP launch profile được tài liệu hiện tại ghi là `http://localhost:5206`; kiểm tra output runtime nếu port thay đổi. Frontend thường chạy `http://127.0.0.1:5173` và proxy `/api` tới API.

### EF migrations

`dotnet-tools.json` khai báo local `dotnet-ef` 10.0.12. Tại lần kiểm tra 2026-12-09, SDK là `10.0.404`; `dotnet ef --version` yêu cầu restore local tool, còn global `dotnet-ef.exe` 10.0.12 chạy được trực tiếp từ `%USERPROFILE%\.dotnet\tools`. Migration command chỉ dùng sau khi được cho phép rõ; trước khi cập nhật database cần kiểm tra effective connection string, `DB_NAME()` và migration history, review pending `Up()` và có kế hoạch backup:

```powershell
dotnet tool restore
dotnet ef migrations list --project .\CommercialWms.Api\CommercialWms.Api.csproj --startup-project .\CommercialWms.Api\CommercialWms.Api.csproj
dotnet ef database update --project .\CommercialWms.Api\CommercialWms.Api.csproj --startup-project .\CommercialWms.Api\CommercialWms.Api.csproj
```

Trong một môi trường trước đây `dotnet ef` không được resolve dù tool restore; global executable tại `%USERPROFILE%\.dotnet\tools\dotnet-ef.exe` chạy được. Nếu gặp lại, kiểm tra `dotnet tool list --local`, PATH và SDK; không tự đổi phiên bản.

## C. Kiến trúc và luồng

1. React pages gọi API modules/services; browser gửi JWT bearer token. UI không phải lớp bảo vệ duy nhất.
2. Controllers xác thực quyền/warehouse scope và chuyển request DTO, actor từ JWT xuống services.
3. Services kiểm tra chuyển trạng thái, reference, quantity, role boundary nghiệp vụ, thực hiện thay đổi EF trong transaction và ghi AuditLog/InventoryTransaction.
4. `CommercialWmsDbContext` cấu hình SQL Server và áp dụng các lớp Fluent API trong `Data/Configurations`.
5. EF migrations là nguồn thay đổi schema. Không dùng `EnsureCreated`, tự động update database lúc startup hoặc SQL baseline để dựng schema.

Các luồng cốt lõi:

- **Receiving:** PurchaseOrder → GoodsReceipt → check-in số lượng → QC → xác nhận/put-away theo lô và bin. Chỉ lượng Accepted đủ điều kiện mới ghi tăng balance và Receipt ledger.
- **Outbound:** SalesOrder → Admin approval → reservation → chuẩn bị → QC theo dòng → ghi ActualShippedQuantity → Issue theo lượng thực xuất/QC đạt → mark delivered. Xác nhận đã giao không ghi Issue lần nữa.
- **Request/transfer:** Request workflow độc lập với việc ghi tồn kho. Approval, source acceptance và tạo StockTransfer không ghi ledger. TransferOut chỉ ghi khi xác nhận xuất thực tế; TransferIn chỉ ghi theo QC Accepted sau khi nhận. Admin hoặc Manager được phân công đúng kho thực hiện các thao tác được backend cho phép; không qua bin-relocation Inventory API.
- **ExternalDispatch:** có luồng theo dõi planned, QC-passed và actual quantities; chỉ lượng thực xuất hợp lệ được ghi Issue theo implementation hiện tại.
- **Authorization:** JWT có user/role/warehouse-scope; backend kiểm tra role và kho. Không tin WarehouseId/EmployeeId do client tự khai.

## D. Quyết định nghiệp vụ đã chốt

Các quy tắc sau được nêu trực tiếp trong yêu cầu người dùng và phải giữ nguyên. Việc có code không tự nó chứng minh đã được kiểm thử đầy đủ.

### Đã xác nhận bởi người dùng

- `WareHouse` là database đích; tuyệt đối không ghi hoặc apply migration vào `A`.
- Không migration/provision/seed tự động khi khởi động; không xóa dữ liệu; không commit/push khi chưa được yêu cầu.
- Yêu cầu cấp hàng: Branch Manager/Staff tạo yêu cầu Transfer trong phạm vi kho mình; server lấy kho đích từ scope và bỏ qua route do client tự khai. Admin hoặc Manager kho tổng có đúng warehouse scope được xem/duyệt/từ chối theo quyền; người tạo không tự duyệt. Từ chối phải có lý do; không sửa yêu cầu đã gửi duyệt.
- Luồng cấp hàng: phải có approval và source acceptance của kho nguồn hiện hành trước khi tạo StockTransfer. Source acceptance gắn với assignment version; đổi nguồn giữ lịch sử cũ nhưng acceptance cũ không được dùng cho nguồn mới. Approval, tạo chứng từ, shipment, receipt và QC là các bước riêng.
- Lưu riêng actor, thời điểm và quyết định approval với source acceptance; không dùng `ApprovedByUserId` hiện tại để suy diễn actor cho quyết định khác. Từng StockTransferDetail liên kết RequestLine gốc; có thể chia theo lot/bin và nhiều đợt; tổng cấp không vượt số đã duyệt.
- Reassignment giữ lịch sử source cũ, nhưng acceptance cũ không có hiệu lực với source mới. Legacy transfer không được tự gán Request lineage.
- RequestLine con phải thuộc đúng Request gốc; giữ nhất quán Request/Product/Unit và không cho sửa/reparent lineage sau khi tạo. Không tự suy diễn quantity fulfillment authoritative.
- Một RequestLine có thể chia nhiều StockTransferDetail theo lot/bin; mỗi detail có quantity riêng; tổng detail phải đúng lượng được phép tạo ở giai đoạn đó và không vượt quantity nguồn. Không tự giả định RequestLine con bị giới hạn bởi quantity dòng gốc nếu chưa có fulfillment authoritative; không tự chuyển đổi unit.
- `IX_StockTransferDetails_TransferId_WmsRequestLineId` phải là index NON-UNIQUE, lọc `WmsRequestLineId IS NOT NULL`, để nhiều detail cùng RequestLine được phép. Giữ composite FK/CHECK bảo vệ Transfer → Request → RequestLine và Product/Unit consistency; Legacy và Request-linked transfer phải phân biệt, dữ liệu Legacy giữ nguyên.
- Tạo StockTransfer tạo chứng từ và reservation theo từng StockTransferDetail; tăng `InventoryBalance.QuantityReserved` nhưng không đổi `QuantityOnHand` hoặc ghi ledger. Allocation phải nằm trong tồn khả dụng và reservation được tạo nguyên tử. Shipment ghi TransferOut theo số thực xuất, đồng thời giảm OnHand và reservation đúng lượng; phần chưa xuất tiếp tục được giữ. Receipt không ghi tăng tồn; QC Accepted mới ghi TransferIn và tăng tồn khả dụng, QC Rejected không tăng tồn. Request không Completed chỉ vì đổi status; phải dựa vào số đã xuất/nhận/QC.
- Request fulfillment phân biệt số yêu cầu, số duyệt, số xuất, số nhận và QC Accepted/Rejected. Hỗ trợ shipment/receipt/QC nhiều đợt, giữ đơn vị gốc và không tự chuyển đổi unit.
- Inventory `/api/inventory/transfers` chỉ chuyển vị trí trong cùng warehouse; từ chối khác kho kể cả Admin, trước mọi thay đổi balance/ledger. Bin relocation cùng kho vẫn phải hoạt động.
- Receiving: phân biệt lượng nhận vật lý, Accepted, Rejected/held. Chỉ lượng QC được duyệt mới vào tồn khả dụng; không post trùng khi retry. Có phân bổ nhiều lot/bin và tổng lượng phân bổ phải đúng.
- Outbound: planned quantity khác actual shipped quantity. Chỉ lượng thực xuất và QC đạt mới ghi Issue/trừ tồn. Lượng chưa xuất giữ reservation thích hợp; QC fail không xuất; mark delivered không trừ tồn lần hai.
- ExternalDispatch: tách PlannedQuantity, QcPassedQuantity và ActualShippedQuantity; QC không đạt không được xuất; chỉ lượng thực xuất hợp lệ ghi Issue/trừ tồn. Partial shipment và retry không được tạo Issue trùng.
- Actor: không tạo Employee giả hoặc tự gán Employee. Admin không liên kết Employee vẫn cần nhận diện trong audit theo UserId/UserName; `EmployeeId` được để null khi không có claim/link hợp lệ.
- Phân quyền phải được enforce ở backend; người dùng bị giới hạn warehouse được phân công.

### Đã triển khai theo source, nhưng không đồng nghĩa mọi hành vi live đã được PO nghiệm thu

- Role gates cụ thể trong source hiện tại: PO management Admin; Receiving create/check-in Manager hoặc Staff, QC Manager hoặc QualityControl, finalize/cancel Manager; SalesOrder create/confirm và delivery prepare/ship/mark-delivered Manager hoặc Staff, SalesOrder approval Admin, delivery QC Manager hoặc QualityControl, cancellation Manager. Admin có bypass scope ở một số API; Inventory bin relocation vẫn được service giới hạn cùng kho, kể cả Admin. Kiểm tra controller/service trước khi sửa vì các quyền có thể đổi.
- Request, StockTransfer lineage và các migration M1 có trong source. Hãy xem migrations và tests trước khi sửa.
- Outbound giữ lượng chưa xuất trong reservation theo unit test/implementation; cần SQL integration xác nhận riêng nếu task yêu cầu.
- `AuditActor` mới thêm UserId/UserName vào JSON `OldValues`/`NewValues`; đây là implementation không migration theo precedent `AdminAuditLogFactory`. Yêu cầu giữ dấu vết người dùng đã được nêu; chọn JSON thay cho cột UserId chuẩn hóa là quyết định triển khai của AI, chưa có bằng chứng người dùng chốt representation này.

### Đang đề xuất hoặc chưa được xác nhận

- Không tự coi `docs/NEXT-WORK-PLAN.md` là cam kết sprint hoặc quy tắc Product Owner. Tài liệu đó tự ghi là kế hoạch đề xuất, được viết trước nhiều quyết định/triển khai sau.
- Những chính sách FEFO/FIFO, làm tròn chuyển đổi unit, hoàn trả/hoàn tiền, mọi status transition ngoài các quy tắc nói trên, và phạm vi hoàn thiện các module Returns/Payments/Stock Count cần xác nhận nếu phát sinh thay đổi.
- Không thêm tầng Floor: schema hiện tại không có Floor entity/table; thay đổi cần yêu cầu/schema approval riêng.

## E. Công việc đã hoàn thành và bằng chứng

### Nền tảng schema, API và UI

- Codebase có DbContext, entity/configuration, controllers/services, React UI và migration history. Thiết kế ban đầu yêu cầu 56 bảng; các migration sau bổ sung Identity, Requests/Notifications, lineage và workflow. Không suy số bảng hiện tại chỉ từ số entity ban đầu.
- `CommercialWms.Api/` và `CommercialWms.Api.Tests/` target `net10.0`; EF package versions 10.0.12.
- README ghi API catalog, supplier, warehouse, auth, inventory, receiving, outbound và các feature khác; cần dùng endpoint/source hiện tại thay vì xem bảng API cũ là toàn diện.
- Bằng chứng chạy live ở các phiên trước khác với test unit; các con số/fixture sống có thể đã đổi. Không giả định dữ liệu hiện tại giống checkpoint.

### Authentication và warehouse authorization

- Identity/JWT: đăng nhập username/email, hash password qua Identity, token có expiry, lockout, Admin bootstrap bằng secret ngoài source; role và warehouse claims được làm mới từ trạng thái hiện tại theo `Program.cs`.
- Backend có scoped authorization; report service/filter cũng được giới hạn kho theo thay đổi trước đó.
- `AuthControllerTests` kiểm tra token/identity; `WarehouseScopeAuthorizationServiceTests` kiểm tra role/scope và cross-warehouse denial.
- Không có mật khẩu hoặc JWT secret trong hồ sơ này.

### Receiving / Outbound / ExternalDispatch

- Receiving service có create/check-in/QC/finalize/cancel; xác nhận chỉ post accepted quantity đủ điều kiện và yêu cầu allocations khớp. UI hỗ trợ split put-away lot/bin. `HeldQuantity` được tính từ phần Received chưa phân loại; service từ chối finalize nếu `AcceptedQuantity + RejectedQuantity != ReceivedQuantity`. Vì vậy lượng held chưa giải quyết không thể đi qua finalization hiện tại; cần xem đây là hạn chế cần Product Owner xác nhận/xử lý, không báo cáo là “held inventory workflow” đã hoàn chỉnh. Khi chốt phiếu, InventoryTransaction ghi EmployeeId của người chốt; audit check-in/QC/finalize/cancel lưu actor claims và WarehouseId trong payload.
- Outbound có actual shipment field độc lập với planned `Quantity`, QC per detail, shipment validation và legacy fallback `ActualShippedQuantity ?? Quantity`. Xuất kho chỉ trừ actual quantity; phần chưa xuất còn reservation để tiếp tục xử lý; bước MarkDelivered chỉ đổi trạng thái, không post tồn lần nữa. Audit theo phiếu xuất lưu actor claims và WarehouseId tường minh.
- Migration P4 thêm nullable `decimal(18,3)` và CHECK `NULL OR 0 <= ActualShippedQuantity <= Quantity`; NULL cũ được giữ để tương thích legacy.
- ExternalDispatch có các migration/source cho planned/QC/actual outcomes; kiểm tra status database trước khi kết luận migration live.
- Request fulfillment đã nối Request → source approval/acceptance → StockTransfer → shipment → receipt → QC; backend giới hạn warehouse scope, ghi history/notification và idempotency key/payload hash cho shipment, receipt, QC. StockTransfer allocation được giữ bằng `StockReservations.StockTransferDetailId`; shipment tiêu thụ đúng reservation, retry không trừ lặp. History của tạo transfer, shipment, receipt, QC và progress ghi actor cùng WarehouseId. Concurrent unique/deadlock conflicts được trả dạng 409; SQL concurrency chưa được integration-test.
- Frontend Requests UI dùng API thật: tạo/sửa Draft, lọc, xem tiến độ/history, duyệt/từ chối, phân bổ lot/bin, shipment/receipt/QC; state thao tác tách theo request, cùng payload giữ operation ID khi retry. Giao diện được cập nhật theo dạng bảng responsive với search mã phiếu, filter trạng thái/requester/source/destination/date, sort và pagination client-side trên list API; KPI/badge trạng thái lấy từ danh sách thực. Chi tiết mở bằng modal rộng, nhóm thông tin phiếu/sản phẩm/điều phối/lịch sử; giữ các action và điều kiện quyền/trạng thái cũ.
- List endpoint hiện chỉ trả `lineCount`, không có aggregate quantity. Bảng hiển thị cột “Dòng hàng” thay vì giả lập tổng số lượng; Requested/approved/shipped/received/QC quantities hiện trong chi tiết theo dữ liệu API.
- Files chính của Request work: `CommercialWms.Api/Services/RequestsService.cs`, `Controllers/RequestsController.cs`, `Contracts/Requests/RequestContracts.cs`, các entity/configuration WmsRequest/WmsRequestLine/WmsRequestHistory/StockTransferDetail, `CommercialWms.Api.Tests/RequestsAndNotificationsTests.cs`, `CommercialWms.Web/src/pages/RequestsPage.tsx`, `src/services/requestApi.ts`, `src/types/requests.ts`.
- Request operational routes: `POST /api/requests/{id}/ship`, `/receive`, `/quality`; route create StockTransfer yêu cầu approval và source acceptance hiện hành. StockTransfer creation chỉ tạo chứng từ; không tạo ledger. Manager/Staff source role được ship; Manager/Staff destination role được receive; Manager/QualityControl destination role được QC; Admin được bypass scope theo implementation.
- Backend test trước review P5 83/83; kết quả cập nhật trong review 2026-12-09 xem phần G/J. API build PASS với warning `CS8629` tại `ReportsService.cs:474`. Frontend build PASS; có cảnh báo bundle >500KB. `npm run lint` exit 0; còn 2 warning tại `ExternalDispatchPage.tsx` về set-state-in-effect và hook dependencies; không có lint warning mới trong `RequestsPage.tsx`.
- EF `migrations has-pending-model-changes` đã PASS trước review; kết quả kiểm tra lại và giới hạn (chỉ model/snapshot, không phải DB history) được ghi ở phần G/J.
- Các test Request mới dùng EF InMemory; chưa chạy SQL Server integration/API live. Không kết nối hoặc ghi `WareHouse` hay `A` trong lần này.
- Đây là test/build source, không phải chứng nhận full live HTTP/database workflow.

### Audit actor

- `AuditActor.FromClaimsPrincipal` đọc `NameIdentifier`, identity name và `employee_id`.
- Service audit giữ `EmployeeId` nếu actor có claim; actor unlinked vẫn để FK null nhưng lưu UserId/UserName trong JSON.
- Test coverage: `PurchaseOrderCreationAndSubmission_AreRecordedInAuditHistory`, `DraftOrderMustBeApprovedBeforeStockCanBeReserved`, và test Auth claim mapping.
- Trước thay đổi, AuditLogs của Admin unlinked quan sát được có `EmployeeId=NULL`; nguyên nhân là account không có Employee link/claim, không phải thiếu identity JWT.

### Các file thay đổi gần đây, đang chưa commit

- Audit/authz: `CommercialWms.Api/Services/AuditActor.cs` (file mới); `Services/IReceivingService.cs`, `Services/IOutboundService.cs`, `Services/ReceivingService.cs`, `Services/OutboundService.cs`, `Controllers/ReceivingController.cs`, `Controllers/OutboundController.cs`; test `AuthControllerTests.cs`, `ReceivingServiceTests.cs`, `OutboundServiceTests.cs`, `WarehouseScopeAuthorizationServiceTests.cs`.
- P4 outbound/frontend hiện diện trong worktree: `Entities/DeliveryDetail.cs`, `Data/Configurations/DeliveryDetailConfiguration.cs`, `Contracts/Outbound/OutboundContracts.cs`, `Data/Migrations/CommercialWmsDbContextModelSnapshot.cs`, migration P4 và designer, `CommercialWms.Web/src/pages/OutboundPage.tsx`, `ReceivingPage.tsx`, `src/types/contracts.ts`, `CommercialWms.Web/README.md`.
- `git status` còn cho thấy nhiều file trong danh sách trên là modified/untracked. Danh sách đầy đủ sẽ khác sau khi tạo hồ sơ này; luôn chạy lệnh mới trước khi sửa.

## F. Database và migrations

### Database

- Target được xác nhận trong README/appsettings example: SQL Server `localhost\SQL2022`, database `WareHouse`.
- `A` là tham khảo và tuyệt đối không được kết nối ghi/apply.
- `CommercialWMS` từng là tên mục tiêu trong yêu cầu khởi tạo ban đầu; yêu cầu sau đã đổi target thành `WareHouse`. `CommercialWMS` không phải target hiện tại.
- P4 đã được apply theo phiên trước: người dùng yêu cầu apply migration cụ thể; kết quả được báo thành công, có backup copy-only đã kiểm tra và xác nhận `__EFMigrationsHistory`, cột nullable và CHECK enabled/trusted. Backup file path chưa được ghi lại trong hồ sơ phiên này.
- Trạng thái DB/migration history **không được truy vấn lại vào 2026-12-08 19:20**. Nếu việc kế tiếp cần DB, kiểm tra connection/DB identity/history read-only trước; không suy từ file migration.

### Migration source order

| Migration | Tình trạng theo bằng chứng hiện có |
|---|---|
| `20261116075251_InitialCreate` | Có trong source; được báo đã áp dụng cùng đợt migration trước P4 |
| `20261205015724_P1AuthWarehouseAdministration` | Có trong source; được báo đã áp dụng cùng đợt migration trước P4 |
| `20261205061946_P2RequestsAndNotifications` | Có trong source; được báo đã áp dụng cùng đợt migration trước P4 |
| `20261206150919_M1RequestLineage` | Có trong source; được báo đã áp dụng cùng đợt migration trước P4 |
| `20261206161955_M1AllowSplitTransferDetails` | Có trong source; được báo đã áp dụng cùng đợt migration trước P4 |
| `20261206164237_M1AddNonUniqueStockTransferDetailIndex` | Có trong source; được báo đã áp dụng cùng đợt migration trước P4 |
| `20261206173221_P3SalesApprovalAndOutboundQc` | Có trong source; được báo đã áp dụng cùng đợt migration trước P4 |
| `20261206174948_P3ExternalDispatch` | Có trong source; được báo đã áp dụng cùng đợt migration trước P4 |
| `20261206175701_P3ExternalDispatchActualQuantities` | Có trong source; được báo đã áp dụng cùng đợt migration trước P4 |
| `20261206181251_P3ExternalDispatchQuantityOutcomes` | Có trong source; được báo đã áp dụng cùng đợt migration trước P4 |
| `20261208012520_P4OutboundActualShippedQuantity` | Có trong source **và được xác nhận apply thành công trong phiên trước** |
| `20261209012230_P5RequestFulfillmentWorkflow` | Có trong source ngày 2026-12-09; **chưa áp dụng**. Thêm ApprovedQuantity, shipment/QC quantities, history OperationId/hash, status/check/index. Shipment và QC columns là nullable, không có backfill/default cho dòng lịch sử: NULL có nghĩa là actual shipment/QC chưa được xác minh. |
| `20261212144248_P6StockTransferReservations` | Được tạo trong source ngày 2026-12-12; **chưa áp dụng**. Thêm nullable `StockReservations.StockTransferDetailId`, FK tới StockTransferDetail và unique filtered index; không backfill reservation cho transfer cũ. Down dừng nếu đã có reservation gắn transfer để tránh xóa lineage. |

Mọi migration khác phải được phân loại bằng `__EFMigrationsHistory` trước khi áp dụng. File mới/untracked không phải bằng chứng migration đã chạy. P5 `Down` xóa cột fulfillment/idempotency và có guard dừng rollback nếu đã có fulfillment status, approved quantity, operation history hoặc shipment/QC values; P6 `Down` dừng nếu có reservation gắn StockTransferDetail. Guard không thay thế backup hay kế hoạch rollback. P5 và P6 chưa được apply; database history không được truy vấn trong review này.

## G. Trạng thái tại thời điểm bàn giao

### Hoàn thành và đã xác minh bằng test/build

- API build pass trong review ngày 2026-12-09 (warning `CS8629` ở `ReportsService.cs:474`, không liên quan P5). Backend tests **85/85 passed** sau khi thêm regression tests cho transfer legacy quantities chưa biết và reassign branch supply sang branch source; cũng kiểm tra shipment/receipt/QC quantity âm, lô, bin thiếu/inactive/cross-warehouse, split allocation, partial/full fulfillment, duplicate/reused-operation retries, over-shipment và role/scope.
- Frontend build pass sau thay đổi hiển thị legacy quantities unknown; warning bundle >500KB. Lint exit 0, với 2 warnings hiện hữu ở `ExternalDispatchPage.tsx`.
- EF `migrations has-pending-model-changes` được chạy lại bằng global `dotnet-ef` 10.0.12: PASS, không có thay đổi model kể từ migration. Đây chỉ xác minh model/snapshot, không phải database migration history.
- Audit actor mapping, EmployeeId optionality, Receiving/Outbound actor forwarding, role-scope controller checks có test.
- 2026-12-12 Receiving follow-up: test chạy check-in → QC → finalize cho 10 received / 6 accepted / 4 rejected; chỉ 6 được ghi vào tồn, retry finalize không ghi lần hai. Xác minh transaction dùng EmployeeId người chốt chứ không phải người tạo phiếu; audit của check-in/QC/finalize chứa actor và WarehouseId. API build PASS (0 warnings/errors), backend 85/85 PASS, frontend build và lint PASS (build có cảnh báo bundle >500KB). Test là EF InMemory; không chạy API live hoặc SQL Server.
- 2026-12-12 Outbound follow-up: thêm WarehouseId vào audit payload cho reserve, picking, QC, ship, mark-delivered và cancel; regression tests xác nhận actor claims + EmployeeId + WarehouseId, transaction Issue gắn người xuất. Existing tests vẫn xác minh QC failure không trừ tồn, actual/partial shipment, reservation remainder/release, over-shipment, duplicate ship và giao hàng không trừ tồn lần hai. API build PASS (1 cảnh báo `CS8629` ở `ReportsService.cs:474`, 0 lỗi); backend 85/85 PASS; frontend build PASS (cảnh báo bundle >500KB); lint PASS. UI đã có thao tác và lỗi API; không sửa frontend. Toàn bộ test dùng EF InMemory, chưa chạy API live/SQL Server.
- 2026-12-12 Request → StockTransfer: bổ sung reservation thật theo StockTransferDetail; chỉ tạo transfer khi available stock đủ, tăng `QuantityReserved` atomically, giữ phần chưa xuất, shipment giảm reservation và OnHand đúng thực xuất, chuyển reservation sang Fulfilled khi hết. P6 add nullable FK/index; không backfill transfer cũ, thiếu reservation link sẽ bị chặn. Sửa history thiếu WarehouseId cho StockTransferCreated, shipment, receipt, QC và các đổi tiến độ. Regression test bao phủ tồn thiếu không để lại reservation, partial shipment/retry giữ số dư đúng, receipt/QC actor-kho và legacy transfer thiếu reservation bị chặn. API build PASS (0 warning/error); backend 85/85 PASS; frontend build PASS (bundle 532.75 kB, cảnh báo >500 kB); lint PASS; `migrations has-pending-model-changes` PASS; `git diff --check` và `git diff --cached --check` PASS. P6 source được tạo nhưng P5/P6 chưa apply; không kết nối database, không seed, commit hoặc push.
- P4 source/schema change và kết quả apply đã được xác nhận ở phiên trước.
- Các migration InitialCreate đến P3 được người dùng báo đã áp dụng trước P4; đây là lịch sử hội thoại, không phải kết quả query mới. Lần `has-pending-model-changes` đã báo không có pending sau phần Auth, nhưng chưa được chạy lại sau P4.

### Đã triển khai, chưa xác minh đầy đủ

- Full live Receiving/Outbound workflow qua UI tới ledger/balance và authorization bằng tài khoản thực tế chưa được xác minh. Audit attribution hiện có regression unit tests (EF InMemory), chưa được kiểm chứng bằng SQL Server/API live.
- Sự tồn tại trạng thái của toàn bộ migration ngoài P4 tại DB cần đối chiếu history trước task database.
- ExternalDispatch live lifecycle và một số API/UI khác chưa có bằng chứng end-to-end tổng thể.

### Đang thực hiện / worktree

- Không có build/test/API process nào còn chạy sau các xác minh cuối. Worktree dirty, chưa commit; giữ nguyên toàn bộ thay đổi có trước về AuditActor/Receiving/Outbound/P4 cùng thay đổi Request fulfillment và P6 trong phiên hiện tại.
- P5 migration `20261209012230_P5RequestFulfillmentWorkflow` và P6 `20261212144248_P6StockTransferReservations` hiện có trong source, chưa apply. P6 chỉ thêm nullable reservation FK/index, không backfill; transfer cũ không có reservation lineage và bị chặn khi shipment cho tới khi được đối soát bằng chứng từ. `has-pending-model-changes` là kiểm tra offline, không xác minh migration history hoặc schema DB.
- P5/P6 chỉ có thể thử trên database disposable/isolated sau khi được phép; thứ tự cần theo migration chain. Chưa xác minh SQL Server migration Up/Down, concurrency, rollback hoặc tương thích dữ liệu nghiệp vụ. Không kết nối database trong nhiệm vụ hiện tại.
- Request → StockTransfer allocation UI/API nay đồng bộ cho Admin và Manager đúng kho nguồn. Manager chỉ nhận danh sách bin đích qua endpoint giới hạn theo request đã duyệt/được source chấp nhận; inventory options vẫn lấy qua endpoint có warehouse-scope enforcement. Build/test đã được chạy lại ngày 2026-12-12, xem history bên dưới.
- Demo UI đã dọn placeholder Settings/wildcard: sidebar không còn mục Cài đặt không có backend, route wildcard chuyển về trang mặc định thay vì giả lập trang phát triển. Dashboard đã thêm KPI tồn khả dụng, phiếu nhập và đơn xuất lấy từ API thật. Dialog chuyển tồn giờ cố định kho nguồn và loại vị trí nguồn khỏi lựa chọn đích.

### Chưa thực hiện hoặc cần kiểm tra riêng

- Tạo hồ sơ lần 2026-12-08 không chạy build/test/API/database; lần cập nhật 2026-12-09 đã chạy source build/tests như ghi trên nhưng không xác nhận API đang chạy, user credentials hiện tại, hoặc live HTTP/database workflow.
- Returns, Payments, Stock Count, temperature logging, report/settings: completeness chưa xác minh bằng workflow tests.
- Chưa xác nhận mọi API CRUD/role, concurrent SQL behavior, transactional rollback với SQL Server, hoặc mọi UI workflow.

## H. Vấn đề, rủi ro, mâu thuẫn tài liệu

1. **Ưu tiên cao — dirty worktree.** Không có commit boundary cho các thay đổi; migration, code và UI cũ/mới cùng tồn tại. Kiểm tra status/diff trước mọi edit.
2. **Cao — P5/P6 chưa apply.** API Request fulfillment mới cần cột/check/index P5 và transfer reservation P6; runtime WareHouse chưa được xác minh có schema này. Không chạy workflow mới trên database trước khi cả hai migration được review và được phép apply theo thứ tự.
3. **Cao — migration history chưa được truy vấn lại.** P5/P6 có source nhưng chưa apply trong phiên này; các migration InitialCreate–P3 được báo đã apply, P4 có xác nhận apply cụ thể từ phiên trước. Trước khi có thao tác DB, đọc `__EFMigrationsHistory` read-only sau khi xác nhận target.
4. **Cao — live SQL workflow coverage còn hạn chế.** Unit tests dùng InMemory; không thay thế SQL Server concurrency/FK/transaction tests. API chưa chạy với WareHouse trong nhiệm vụ này.
5. **Cao — transfer lịch sử thiếu actual shipment/QC.** P5 không suy actual quantity; cột mới sẽ NULL cho dữ liệu cũ. Service chặn mọi thao tác fulfillment tiếp theo trên transfer có bất kỳ shipment/QC quantity chưa biết; cần quy trình đối soát có bằng chứng trước khi mở lại. Không đổi NULL thành zero hoặc ReceivedQuantity một cách tự động.
6. **Cao — P6 reservation chưa apply.** StockTransfer mới cần P6 để lưu link reservation; không shipment transfer mới trước khi P6 được apply ở môi trường được phê duyệt. Transfer cũ không được backfill reservation tự động và sẽ bị chặn nếu thiếu reservation link. Reservation còn lại được giữ tới khi ship; hiện không có thao tác hủy StockTransfer sau khi tạo để giải phóng lượng chưa xuất.
7. **Trung bình — Admin EmployeeId null là thiết kế hợp lệ.** Audit metadata mới lưu actor trong JSON; đây không phải normalized FK/UserId column. Nếu cần truy vấn actor có cấu trúc, schema migration cần yêu cầu/approval riêng; không tạo Employee giả.
8. **Đã xử lý — UI/backend manager allocation mismatch.** Frontend hiển thị form cho Admin hoặc Manager có đúng source scope sau khi request Approved và source acceptance hiện hành. API trả destination bins theo request cụ thể; service vẫn kiểm tra quyền source, trạng thái, acceptance, active warehouse/bin, lot/product, tổng approved quantity và tồn khi xuất. Các vai trò/kho khác bị từ chối trong tests.
9. **Đã xử lý/chưa tái hiện — build warning:** `CS8629` tại `ReportsService.cs:474` xuất hiện trong một số phiên build trước, nhưng API build mới nhất ngày 2026-12-12 đạt 0 warnings/errors. Nếu warning quay lại, kiểm tra Reports riêng; không thuộc scope Request workflow.
10. **Tài liệu lỗi thời:**
   - Root `README.md` có các kết luận cũ về migration P1/P2/M1/P3/P4 pending và workflows chưa có; phải đối chiếu từng mục, không tự thay toàn bộ trong một task khác.
   - `docs/IMPLEMENTATION-STATUS.md` mang audit snapshot 2026-11-19 và nói auth/workflow chưa có, trước nhiều thay đổi mới.
   - `docs/WMS Business Documentation/07-api-and-data-map.md` khẳng định nhiều API hiện không tồn tại; source hiện có Receiving/Inventory/Outbound/Requests controllers.
   - `docs/WMS Business Documentation/04-business-rules.md` còn các placeholder `[CẦN ĐIỀN]` cho quy trình đã được yêu cầu xác nhận sau ngày tài liệu đó.
   - `DATABASE_SETUP.md` là hướng dẫn tổng quát apply migration/seed; không phải phê duyệt áp dụng vào môi trường dùng chung.
7. **Schema nguồn:** đường dẫn canonical trong các yêu cầu cũ khác nhau; file SQL hiện ở root `databaseA.sql`. Không thực thi file này.
8. **Danh sách nghiệp vụ live:** các checkpoint có thông tin workflow/demo khác nhau theo thời điểm. Không dựa vào ID chứng từ hoặc số tồn trong checkpoint; đọc read-only lại khi cần.

## I. Kế hoạch tiếp theo

**Nhiệm vụ tiếp theo:** sau khi được phép, thử P5 rồi P6 trên SQL Server database disposable/isolated; trước đó xác nhận migration history và thiết kế đối soát có bằng chứng cho transfer legacy NULL quantities/thiếu reservation. Không apply vào WareHouse nếu chưa có yêu cầu riêng. Cần quyết định nghiệp vụ riêng nếu muốn cho phép hủy StockTransfer đã tạo để giải phóng lượng chưa xuất; hiện allocation tiếp tục được giữ đến khi ship.

1. Tại repository root chạy `git status --short`; giữ nguyên mọi thay đổi trước đó.
2. Xác nhận/thiết kế cách reconcile legacy shipment/QC values bằng nguồn chứng từ có kiểm chứng. Không tự suy/seed quantities; sau reconcile cần test thao tác tiếp tục.
3. Chỉ sau khi được phép, chạy P5 trên SQL integration-test database tách biệt (không phải `A` hay `WareHouse`); kiểm tra migration Up/Down, constraints, duplicate/concurrency, bin/balance/ledger/status. Chưa xác minh SQL transaction, concurrency hay database compatibility.
4. Chỉ apply P5 vào `WareHouse` khi có yêu cầu riêng, sau xác nhận server/database/history, backup và review; không apply `A`.
5. API build pass; warning `CS8629` tại `ReportsService.cs:474` thuộc phần Reports. Frontend build pass nhưng bundle >500KB. Lint exit 0, 2 warnings ngoài scope tại `ExternalDispatchPage.tsx`.
6. Riêng Receiving held quantity vẫn cần quyết định nghiệp vụ: hiện finalize yêu cầu Accepted + Rejected bằng Received.

## J. Lịch sử công việc tóm tắt

| Ngày (2026) | Công việc và kết quả |
|---|---|
| 11-16 | Initial Code First migration/source baseline (`InitialCreate`) và model gốc. |
| 12-05 | P1 Identity/warehouse administration; P2 Requests/Notifications. Auth được triển khai sau đó: JWT, bootstrap Admin, user/role/warehouse assignment. |
| 12-06 | M1 Request/StockTransfer lineage, split transfer details và non-unique filtered index; P3 sales approval/outbound QC và ExternalDispatch quantity workflow/migrations. |

### 2026-12-13 — Tách SystemAdmin và giới hạn VanCoTester

- Thêm role `SystemAdmin` và `VanCoTester`; `VanCoAdmin` là định danh duy nhất được phép đăng nhập với đúng một role `SystemAdmin`. Backend kiểm tra tính duy nhất khi phát hành token và ở mỗi lần xác thực token; tài khoản có tên VanCoAdmin sai role hoặc tài khoản khác nhận SystemAdmin đều bị từ chối. SystemAdmin không được gán role `Admin` nghiệp vụ.
- API có role-boundary middleware: SystemAdmin chỉ vào `/api/admin/*`, `/api/auth/me` và `GET /api/Warehouses` (dữ liệu cho màn quản trị). Tester chỉ vào Products, Receiving, Outbound và `/api/auth/me`; không được ghép VanCoTester với role khác. Các route mutation cấu trúc kho và quản trị người dùng/phân quyền yêu cầu SystemAdmin.
- `AdminUsersController` chặn tạo username VanCoAdmin, không cho tạo tài khoản với role được bảo vệ, không cho tự thay role, không cho gán SystemAdmin, và chỉ cho sửa role trong allowlist. VanCoTester được yêu cầu là role duy nhất. Tài khoản VanCoAdmin không thể sửa/khóa hoặc đổi role qua luồng quản trị thông thường. Login thành công, bootstrap Admin, tạo/khóa tài khoản và thay đổi role được ghi AuditLog. Frontend có vùng System Administration riêng và giới hạn route/menu tester; backend vẫn là nguồn quyết định quyền.
- Provisioning được thực hiện bằng lệnh tường minh `--provision-system-admin --confirm-system-admin-database WareHouse`; giới hạn Development, SQL Server `localhost\SQL2022`, database `WareHouse`, và yêu cầu password qua `Authentication:SystemAdmin:Password` trong User Secrets/environment. Service yêu cầu P1 migration đã áp dụng, không chạy migration. Mật khẩu lần đầu không được hardcode.
- **Chưa tạo tài khoản VanCoAdmin:** đã chạy command kiểm tra trên đúng target và xác nhận P1 migration hiện diện, nhưng lệnh dừng vì `Authentication:SystemAdmin:Password` chưa được cấu hình. Trước khi phát hiện password thiếu, các role lookup/creation nằm trong transaction; lỗi khiến transaction rollback. Không có tạo user, role hay audit nào được commit. Có kết nối SQL Server để xác nhận target và migration history; không chạy migration hoặc seed. Chưa thực hiện đăng nhập live.
- **Migrations:** không tạo migration/schema change; các role được tạo bằng RoleManager trong provisioning command. P1 migration phải tồn tại trước provisioning.
- **Kiểm thử:** backend build PASS, 0 warning/error sau thay đổi; toàn bộ backend tests PASS 100/100, gồm account reserved, escalation role, hợp lệ/không hợp lệ khi đăng nhập SystemAdmin, API boundary và tester allowlist. Frontend `npm run build` và `npm run lint` PASS; build còn warning bundle >500KB. `git diff --check` và `git diff --cached --check` PASS. Không chạy provisioning thành công, không có API live verification.
- Một lượt build/test chạy đồng thời va chạm cache Static Web Assets; đó là lỗi file-lock do hai lệnh song song. Chạy lại tuần tự: API build và test đều PASS.
- README được cập nhật với quy trình provision, quyền thực tế và giới hạn đổi mật khẩu. **Không có cờ đổi mật khẩu bắt buộc ở lần đăng nhập đầu** trong model hiện tại; cần migration/thiết kế riêng nếu yêu cầu này vẫn bắt buộc.
- **Việc tiếp theo chính xác:** người quản trị cung cấp một password mạnh qua `dotnet user-secrets set "Authentication:SystemAdmin:Password" "<strong-unique-password>" --project CommercialWms.Api`, sau đó chủ động xác nhận chạy lại command provisioning trên `WareHouse`. Không tự chạy lại nếu chưa có password và xác nhận. Sau khi tạo, test login/API với tài khoản thật và cân nhắc quy trình thay password ban đầu có kiểm soát; không dùng bootstrap Admin cho VanCoAdmin.
| 12-08 | P4 `ActualShippedQuantity` nullable decimal + CHECK được apply vào `WareHouse` sau kiểm tra/backup; legacy NULL được giữ. Receiving split put-away và Outbound actual quantity/QC/ledger behavior được cập nhật/test. |
| 12-08 (phiên gần nhất) | Điều tra Admin audit `EmployeeId=NULL` và warehouse scope. Thêm `AuditActor`, chuyển actor claims xuống Receiving/Outbound audit, bổ sung test claim/audit và controller role-scope. 79/79 tests pass; API build pass với `CS8629`; `git diff --check` không có lỗi whitespace. Không truy cập DB hoặc apply migration trong phiên này. |
| 12-08 19:20 | Tạo hồ sơ bàn giao này sau khi đọc README, business docs, source và migration list; không sửa code hoặc truy cập database. |
| 12-09 | Review P5 và workflow source-to-UI. Bỏ backfill `ShippedQuantity=ReceivedQuantity`; shipment/QC columns nullable để giữ historical values là unknown; UI hiển thị cần đối soát và API chặn xử lý tiếp trên transfer thiếu history. Làm `Down` fail-fast nếu đã có dữ liệu P5; kiểm tra reassign branch supply chỉ tới Central. Bổ sung regression tests (legacy NULL, reassignment, số lượng âm, bin thiếu/inactive/cross-warehouse). Backend 85/85 pass; API build pass (final invocation 0 warnings; earlier invocation surfaced CS8629); frontend build pass với bundle warning; lint exit 0 với 2 warning ExternalDispatch; EF pending-model check pass. Không kết nối SQL Server; P5 chưa apply. Manager allocation UI/API mismatch và reconciliation legacy transfer vẫn còn. |
| 12-12 | Đồng bộ quyền tạo StockTransfer giữa API/UI. Thêm endpoint GET allocation-options giới hạn theo Request, source scope, trạng thái Approved và source acceptance; Manager đúng kho có thể lấy bin đích, Admin giữ quyền hiện có. Frontend chỉ tải options khi đúng vai trò/trạng thái và tiếp tục lấy tồn qua Inventory API có scope. Test xác nhận Admin/Manager đúng kho được phép; Manager kho khác, Staff, QC và branch requester bị từ chối. Hoàn thiện demo UI: Dashboard hiển thị KPI tồn/nhập/xuất từ API, bỏ mục Settings placeholder, wildcard chuyển về trang mặc định, dialog chuyển tồn giới hạn cùng kho và loại vị trí nguồn. Dọn warning React effect trong ExternalDispatch bằng bỏ setState đồng bộ trong effect. API build 0 warning/error; backend 85/85 PASS; frontend build PASS với cảnh báo bundle; lint exit 0 không còn warning. Không kết nối DB, migration, seed, commit hoặc push. |

- **12-12 (Receiving):** Sửa InventoryTransaction.CreatedByEmployeeId lấy actor chốt nhập, không lấy người tạo receipt. Bổ sung WarehouseId vào audit payload cho check-in, QC, finalize (kể cả nhánh toàn rejected) và cancel; audit vẫn giữ Actor claims. Cập nhật test luồng check-in → QC → finalize: Accepted 6/10 vào tồn, Rejected 4 không vào tồn, retry bị chặn, transaction và audit gắn đúng actor/kho. API build PASS (0 warning/error); backend 85/85 PASS; frontend build PASS (cảnh báo bundle >500KB); lint PASS. Không có thay đổi frontend; không kết nối database, migration, seed, commit hoặc push.
- **12-12 (Outbound):** Rà soát luồng đơn xuất → duyệt → reserve → picking/QC → actual shipment → giao. Backend đã giữ đúng quantity/reservation/ledger, QC gate, partial shipment, duplicate blocking và không trừ tồn khi giao; UI đã có đủ action và lỗi API. Sửa audit theo phiếu để lưu WarehouseId cùng actor claims; thêm assertion đầu-cuối và cancellation. API build PASS (một cảnh báo `CS8629` ngoài phạm vi); backend 85/85 PASS; frontend build PASS (bundle >500KB warning); lint PASS. Không kết nối DB, migration, seed, commit hoặc push.
- **12-13 (Requests UI):** Làm mới riêng `RequestsPage`: form tạo yêu cầu thu gọn dạng expandable; KPI số lượng từng trạng thái lấy từ list API; bảng responsive trung tâm, tìm mã phiếu, lọc trạng thái/kho requester/source/destination/ngày, sắp xếp và phân trang client-side. Badge status dùng nhãn Việt và màu tiết chế; chi tiết chuyển thành modal rộng, nhóm thông tin phiếu, sản phẩm/fulfillment, hành động phân bổ/xuất/nhận/QC và history. Giữ request API, workflow, quyền, validation và thao tác đã có. Không thêm thư viện; không sửa backend/database. Bảng dùng “Dòng hàng” thay vì tổng lượng vì list API chỉ cung cấp `lineCount`; số lượng nghiệp vụ vẫn hiện trong detail. `npm run build` PASS (bundle 540.11 kB, warning >500 kB); `npm run lint` PASS. Không kết nối database, không migration/seed, không commit/push.

**Giới hạn lịch sử:** các ngày migration lấy từ migration IDs; tài liệu cũ có snapshot khác thời điểm và không được xem là nhật ký đầy đủ từng phiên.

## K. Hướng dẫn cho AI tiếp nhận

1. Đọc `HO_SO_DU_AN.md`, sau đó root `README.md`, `DATABASE_SETUP.md` và business doc cụ thể liên quan.
2. Chạy `git status --short`; ghi nhận mọi thay đổi chưa commit/untracked trước khi mở edit.
3. Chọn nhiệm vụ kế tiếp theo yêu cầu mới của user; không suy diễn rằng todo/công việc cũ vẫn được cho phép.
4. Chỉ kiểm tra lại nội dung có thay đổi/chưa có evidence; dùng Git diff và targeted tests. Không lặp lại full audit không cần thiết.
5. Tôn trọng quyết định trong mục D; nếu thiếu quyết định thực sự thì báo rõ một blocker cụ thể, không tự biến đề xuất thành nghiệp vụ.
6. Trước tác vụ database, kiểm tra target/history và giới hạn kết nối; tuyệt đối không ghi/apply vào `A`.
7. Không chạy migration, provisioning hoặc seeding lúc startup; không xóa/reset/clean/revert dữ liệu hoặc worktree.
8. Không commit/push nếu user chưa yêu cầu.
9. Sau nhiệm vụ lớn, cập nhật hồ sơ với ngày, file, kết quả test/build, database target/evidence và phần chưa xác minh.

## L. 2026-12-15 — Quick Login VanCoAdmin

- Thêm VanCoAdmin vào đúng Development Quick Login endpoint/danh sách hiện có. Nút điền username `VanCoAdmin` và password từ `Authentication:SystemAdmin:Password`; form vẫn gửi qua `POST /api/auth/login`, không tạo auth bypass. UI nhận role và điều hướng tới `/system-admin`. Endpoint credentials chỉ khả dụng trong Development khi `DemoLogin:Enabled=true` và trả `Cache-Control: no-store`; không ghi password/JWT vào source.
- DemoLogin generic provisioning từ chối username VanCoAdmin, còn SystemAdmin provisioning giữ unique-role guard, xác nhận target `localhost\SQL2022/WareHouse`, kiểm tra P1 migration và không tự chạy migration. Admin/bootstrap/user-role APIs tiếp tục chặn tạo, cấp role, sửa, khóa hoặc đổi quyền tài khoản VanCoAdmin.
- Lần provisioning đầu phát hiện Identity cần Email hợp lệ cho tài khoản không liên kết Employee. Đã gán email nội bộ không gửi thư (`vancoadmin@commercialwms.invalid`); username đăng nhập vẫn là VanCoAdmin. Provisioning sau đó thành công và chạy lại idempotent thành công: chỉ một thành viên SystemAdmin, cùng user VanCoAdmin. Role SystemAdmin và VanCoTester được tạo nếu chưa có; VanCoAdmin có duy nhất SystemAdmin.
- **Database:** tài khoản VanCoAdmin đã thực sự được tạo trong SQL Server `localhost\SQL2022`, database `WareHouse`; ghi role membership và AuditLog theo provisioning, cộng AuditLog đăng nhập khi kiểm thử. Không sửa `A`; không migration, seed hoặc tạo dữ liệu nghiệp vụ. Password ngẫu nhiên được giữ trong .NET User Secrets của môi trường Development; không chép vào hồ sơ.
- **Kiểm thử live:** UI local hiển thị lựa chọn VanCoAdmin; chọn nút → đăng nhập qua API → chuyển đến `/system-admin`, thanh điều hướng/khu vực hiển thị role SystemAdmin. API: VanCoAdmin vào `/api/admin/users` trả 200; `/api/receiving` trả 403; unauthenticated admin endpoint trả 401. Tài khoản legacy Admin đăng nhập thành công nhưng admin API trả 403. Cả bốn quick-login cũ (Admin, Manager, Staff, QualityControl) đều đăng nhập thành công qua API. Provisioning chạy lại không tạo user/role duplicate.
- Regression tests: endpoint quick-login trả entry VanCoAdmin từ secret; login JWT chỉ có `SystemAdmin`; role boundary; account create/role-update từ chối nâng người khác thành SystemAdmin; bootstrap từ chối username reserved; các profile demo hiện có vẫn đăng nhập. Kết quả cuối: backend tests **101/101 PASS**; API build **PASS, 0 warning/error**; frontend build và lint PASS (bundle >500KB warning). Test middleware xác nhận tester allowlist. Không thay đổi ngoài các file quick-login/provisioning/test/tài liệu và phần đang dirty từ các nhiệm vụ trước.
- Database provisioning phát cảnh báo SQL Server rằng MARS tắt savepoints; transaction hoàn tất thành công, không có lỗi. Đây là cảnh báo cấu hình hiện hữu, không làm thay đổi kết quả provisioning.
- Files thay đổi trong nhiệm vụ: `CommercialWms.Api/Services/DemoLoginService.cs`, `Services/SystemAdminProvisioningService.cs`, `CommercialWms.Web/src/pages/LoginPage.tsx`, `CommercialWms.Api.Tests/AuthControllerTests.cs`, `AdminUsersControllerTests.cs`, `README.md` và hồ sơ này.

## M. 2026-12-15 — Ghim chức năng theo tài khoản

- `AppLayout` sắp xếp menu mặc định theo thứ tự Nhập hàng → Xuất hàng → Sản phẩm → các chức năng còn lại; các mục ghim được xếp trước theo thứ tự ghim. Giữ nguyên role filtering hiện có, không hiển thị mục ngoài menu của tài khoản.
- Nhấn giữ một mục 600 ms sẽ mở thao tác ghim/bỏ ghim; ghim yêu cầu xác nhận. Nhiều mục ghim giữ thứ tự thao tác; bỏ ghim trả mục về thứ tự mặc định.
- Tùy chọn được lưu trong `localStorage` theo key `commercial-wms.pinned-features:<userId>`, bền vững qua đăng xuất/đăng nhập trên cùng trình duyệt/origin nhưng không đồng bộ giữa thiết bị. Không có API user preferences phù hợp sẵn, nên không thay đổi backend, database, migration hoặc seed.
- Kiểm tra UI: Manager ghim Yêu cầu kho rồi Tồn kho; thứ tự ghim giữ ổn định qua đăng nhập lại, bỏ ghim trả Yêu cầu kho về vị trí mặc định. Staff có danh sách riêng, không ảnh hưởng danh sách Manager. VanCoAdmin chỉ thấy System Administration. VanCoTester được kiểm tra trên UI với phản hồi `/api/auth/me` giả lập trong trình duyệt: chỉ có Nhập hàng, Xuất hàng, Sản phẩm; ghim Nhập hàng được lưu theo userId kiểm thử và vẫn còn sau tải lại.
- Frontend `npm run build`: PASS; Vite cảnh báo bundle JS 545.62 kB vượt ngưỡng 500 kB. `npm run lint`: PASS. `git diff --check`: PASS. Không chạy backend build/test do không có thay đổi backend; không kết nối hoặc sửa database.
- Files thay đổi trong nhiệm vụ: `CommercialWms.Web/src/layouts/AppLayout.tsx`, `CommercialWms.Web/src/index.css` và hồ sơ này.

## N. 2026-12-15 — Đơn vị cơ sở và quy đổi đơn vị sản phẩm

- Tái sử dụng bảng/entity `ProductUnits` hiện có; không thêm bảng. API tạo/cập nhật sản phẩm nhận danh sách unit mappings, bắt buộc đúng một base unit với hệ số 1; các đơn vị đóng gói có hệ số trực tiếp về base, lớn hơn 0, tối đa 6 chữ số thập phân. Trùng UnitId hoặc trùng tên unit trong cùng sản phẩm bị từ chối.
- UI sản phẩm cho phép chọn base unit, thêm/xóa nhiều unit đóng gói, xem rõ quan hệ quy đổi. Nếu dữ liệu cũ không xác định duy nhất base unit và chưa có lịch sử, UI yêu cầu người dùng chọn tường minh và khai báo lại hệ số; không tự suy diễn. Nếu đã có lịch sử thì chặn sửa base.
- Để không diễn giải sai lịch sử, API không cho xóa hoặc sửa hệ số/unit của mapping đã dùng trong Purchase Order, Goods Receipt, Sales Order hoặc External Dispatch. Không cho đổi base sau khi có tham chiếu nghiệp vụ/tồn kho. Unit cũ không active vẫn được giữ nguyên nếu không thay đổi; không thể thêm mapping mới bằng unit inactive.
- Receiving/Outbound hiện đã lưu số lượng và UnitId người dùng chọn trên các dòng đơn/chứng từ. Các service dùng ConversionToBase đã cấu hình để cộng tồn khi QC accepted, giữ reservation và trừ tồn theo base unit; `InventoryTransaction.QuantityChange` lưu lượng base, liên kết về dòng/chứng từ nguồn. Đã thêm hiển thị hệ số quy đổi trong biểu mẫu Receiving/Outbound.
- Migration `20261215024137_ProductUnitConversionValidation` thêm CHECK `CK_ProductUnits_ConversionToBase` (`ConversionToBase > 0`) lên bảng sẵn có. Script đã kiểm tra chỉ gồm `ALTER TABLE ... ADD CONSTRAINT` và đăng ký migration history. **Chưa áp dụng migration, không kết nối database, không seed**. Trước khi apply cần kiểm tra dữ liệu cũ không có hệ số `<= 0`; migration sẽ báo lỗi thay vì tự sửa các dòng dữ liệu đó.
- Regression tests mới: tạo sản phẩm với base + nhiều hệ số (1/10/100), chặn tỷ lệ 0/âm, bảo vệ xóa/sửa hệ số đã dùng, bảo vệ base sau lịch sử, cho phép sửa legacy mapping không rõ base chỉ khi người dùng khai báo tường minh; Receiving 3 thùng × 100 ghi tồn 300; Outbound 2 hộp × 10 giữ chỗ/trừ tồn 20. Backend tests **111/111 PASS**. API build **PASS**, có 1 nullable warning hiện hữu ở `ReportsService.cs:474`. `has-pending-model-changes`: không có thay đổi model chưa migration. Frontend build và lint **PASS**; Vite vẫn cảnh báo JS bundle 550.83 kB vượt 500 kB. `git diff --check`: PASS (Git có nhắc chuẩn hóa LF→CRLF cho `ProductUnitConfiguration.cs`).
- Chưa xác minh thao tác UI end-to-end qua API thật: backend API không được khởi động để tránh kết nối database; Vite proxy báo connection refused khi thử browser. Không áp dụng migration/seed, không thay đổi DB.
- Files thay đổi: `CommercialWms.Api/Contracts/Products/ProductCreateRequest.cs`, `ProductUpdateRequest.cs`, `ProductUnitContracts.cs`, `Controllers/ProductsController.cs`, `Data/Configurations/ProductUnitConfiguration.cs`, `Data/Migrations/20261215024137_ProductUnitConversionValidation.cs`, file `.Designer.cs` và `CommercialWmsDbContextModelSnapshot.cs`; `CommercialWms.Api.Tests/ProductsControllerTests.cs`, `ReceivingServiceTests.cs`, `OutboundServiceTests.cs`; `CommercialWms.Web/src/pages/ProductsPage.tsx`, `ReceivingPage.tsx`, `OutboundPage.tsx`, `services/catalogApi.ts`, `types/contracts.ts`; và hồ sơ này.

## O. 2026-12-15 — Chi tiết sản phẩm và tồn kho theo kho

- Bảng sản phẩm giữ nguyên cấu trúc; mỗi dòng có thao tác **Chi tiết** mở modal riêng, không dồn dữ liệu vào bảng. Modal hiển thị thông tin catalog, trạng thái/bảo quản, các unit mapping trực tiếp về đơn vị cơ sở và toàn bộ quy định bảo quản có trong `ProductStorageRequirements`.
- `GET /api/Products/{id}/details` trả DTO chi tiết, conversion và các khoảng/ghi chú bảo quản hiện có; không thêm entity, bảng hoặc migration.
- `GET /api/inventory/products/{productId}/summary` tổng hợp `InventoryBalances` qua vị trí kho và lot, trả tồn/giữ chỗ/khả dụng theo kho cùng tổng cộng. Endpoint áp dụng cùng warehouse scope với inventory API hiện tại: user không có warehouse scope nhận 403; admin hiện hành xem toàn bộ phạm vi. Số tồn dùng đơn vị cơ sở; chỉ trả đơn vị nếu xác định duy nhất mapping base. Khi chưa có balance, các tổng là `null` và UI hiển thị “Chưa có dữ liệu tồn kho”, không giả định số 0.
- UI hiển thị trạng thái tải, lỗi API, không có quyền xem tồn, và dữ liệu rỗng riêng biệt; không gọi API inventory qua một trang kết quả phân trang nên tổng từng kho không bị cắt theo page size.
- Regression tests bổ sung: tổng hợp nhiều balance qua hai kho, lọc warehouse scope, trạng thái chưa có balance và 404 cho product không tồn tại. Backend tests **113/113 PASS**; API build **PASS** (còn nullable warning hiện hữu `ReportsService.cs:474`). Frontend build **PASS**, lint **PASS**. Vite tiếp tục cảnh báo bundle JS khoảng 558 kB vượt 500 kB. `git diff --check` **PASS**.
- Không kết nối hoặc sửa database; không chạy migration/seed; không đổi nghiệp vụ Receiving/Outbound.
- Files thay đổi: `CommercialWms.Api/Contracts/Inventory/ProductInventorySummaryResponse.cs`, `Contracts/Products/ProductDetailContracts.cs`, `Controllers/InventoryController.cs`, `Controllers/ProductsController.cs`, `Services/IInventoryService.cs`, `Services/InventoryService.cs`, `CommercialWms.Api.Tests/InventoryServiceTests.cs`, `CommercialWms.Web/src/pages/ProductsPage.tsx`, `src/index.css`, `src/services/catalogApi.ts`, `src/services/inventoryApi.ts`, `src/types/contracts.ts` và hồ sơ này.

## P. 2026-12-15 — Đồng bộ giao diện Modern Warehouse Dashboard

- Tạo lớp giao diện dùng chung trong `CommercialWms.Web/src/index.css`: palette sáng xanh-xám, sidebar sáng và trạng thái điều hướng rõ, bề mặt/panel, typography, bảng, trường nhập liệu, nút, badge, modal và responsive desktop/tablet/mobile. Các bố cục riêng của từng trang được giữ lại; không thay đổi API, quyền, menu filtering, pin theo tài khoản hoặc nghiệp vụ.
- Dashboard bổ sung biểu đồ thanh so sánh số phiếu nhập và đơn xuất từ dữ liệu API; biểu đồ hiển thị loading/error/empty state, không dựng số giả. Thẻ tồn kho hiển thị số dòng balance theo lot/vị trí thay vì cộng lượng base-unit không đồng nhất giữa các sản phẩm.
- Chuẩn hóa nút đăng nhập/khôi phục phiên theo button styles hiện có. Không thêm thư viện UI, không sửa backend/schema/database, không migration/seed.
- Frontend `npm run build`: **PASS**; Vite cảnh báo bundle JS khoảng 559.87 kB vượt 500 kB. `npm run lint`: **PASS**. `git diff --check`: **PASS**. Kiểm tra browser viewport 390px và 768px không có tràn ngang trên màn hình đăng nhập.
- Giới hạn kiểm tra: API demo-account trả HTTP 500 trong phiên kiểm tra, nên chưa thể đăng nhập để xác minh trực quan từng trang và role theo dữ liệu thật; không chạy API/backend để tránh kết nối ngoài ý muốn tới database. Các luồng nghiệp vụ/API không bị sửa.
- Files thay đổi: `CommercialWms.Web/src/index.css`, `src/pages/DashboardPage.tsx`, `src/pages/LoginPage.tsx`, `src/App.tsx` và hồ sơ này.

## Q. 2026-12-15 — Redesign cấu trúc các trang nghiệp vụ và quản trị

- Tiếp tục sau Dashboard: thêm bố cục theo workflow riêng cho Receiving và Outbound; phân cấp tổng quan catalog cho Products; ngữ cảnh tồn kho và lịch sử cho Inventory; luồng yêu cầu → điều phối → QC cho Requests; phần giới thiệu, bộ lọc và kết quả riêng cho Reports. Không ép các trang thành cùng một layout bảng.
- Hoàn thiện nhóm danh mục/quản trị: trang kho làm nổi bật lựa chọn kho và cây vị trí; nhà cung cấp có hồ sơ chi tiết riêng với liên hệ/sản phẩm cung ứng; khách hàng phân nhóm hồ sơ, loại khách và địa chỉ; Brands, Categories, Countries, Currencies, Units và Manufacturers có phần tổng quan riêng; External Dispatch trình bày các bước duyệt → soạn/giữ → QC → xác nhận xuất; Admin Management nhóm tổng quan tài khoản nhân sự, phân công kho và audit.
- Component `ResourceOverview` dùng các con số có sẵn từ API/page state, có trạng thái loading/error và không tạo số liệu mẫu. Workflow cards chỉ mô tả trình tự nghiệp vụ đã có; giữ nguyên route, request/response, validation, quyền, handlers và nội dung thao tác hiện hữu. CSS mới theo scope trang và có breakpoint mobile/tablet.
- Frontend build **PASS**; lint **PASS**. Vite cảnh báo bundle JS **585.23 kB** vượt ngưỡng 500 kB. `git diff --check` **PASS**. Không sửa backend/database, không migration/seed, không commit/push.
- Chưa chụp được ảnh trang nghiệp vụ có xác thực: phiên hiện tại không có session đăng nhập hợp lệ; API demo-account từng trả HTTP 500. Không giả lập token/session hoặc khởi động backend có thể kết nối database. Cần xác minh lại ảnh và luồng theo vai trò khi môi trường đăng nhập khả dụng.
- Files thay đổi cho đợt này: `CommercialWms.Web/src/components/Ui.tsx`, `src/index.css`, `src/pages/ReceivingPage.tsx`, `OutboundPage.tsx`, `ProductsPage.tsx`, `InventoryPage.tsx`, `RequestsPage.tsx`, `ReportsPage.tsx`, `WarehousesPage.tsx`, `SuppliersPage.tsx`, `SupplierDetailPage.tsx`, `ExternalDispatchPage.tsx`, `AdminManagementPage.tsx`, `CustomersPage.tsx`, `ReferenceCatalogPage.tsx`, `BrandsPage.tsx`, `CategoriesPage.tsx` và hồ sơ này. Các thay đổi Dashboard/layout/auth có từ giai đoạn trước vẫn được giữ nguyên.

## R. 2026-12-15 — Thu gọn Dashboard và rà soát responsive

- Giữ nguyên phong cách hero/KPI/chart hiện tại, thu chiều cao hero và KPI, giảm icon, padding và khoảng cách; rút gọn biểu đồ theo chiều dọc nhưng vẫn giữ nhãn, tooltip SVG, chú thích, thống kê kho và hoạt động tồn kho. Không dùng CSS zoom, không xóa dữ liệu hay thành phần nghiệp vụ.
- Chỉ áp dụng padding đầu/cuối nội dung gọn hơn khi đang ở route Dashboard; menu, thứ tự ghim, API, authorization và warehouse scope không thay đổi.
- `npm run build`: **PASS**; `npm run lint`: **PASS**; `git diff --check`: **PASS**. Bundle JS **585.30 kB**, Vite còn cảnh báo vượt ngưỡng 500 kB.
- Kiểm tra viewport 1440, 1366, 768 và 390px bằng Vite local: trang đăng nhập không tràn ngang ở cả bốn kích thước. Chưa thể kiểm tra trực quan Dashboard/trang nghiệp vụ sau xác thực do không có phiên hợp lệ; không giả lập đăng nhập hoặc gọi backend để tránh tác động dữ liệu. Backend/API/database/migration không bị thay đổi.
- Files thay đổi: `CommercialWms.Web/src/layouts/AppLayout.tsx`, `src/pages/DashboardPage.tsx`, `src/index.css` và hồ sơ này.

## S. 2026-12-15 — Redesign trang Receiving

- Thay phần đầu trang bằng header gọn, trạng thái đồng bộ theo truy vấn tab hiện tại và CTA thật cho tạo đơn mua/phiếu nhập. Dải workflow thể hiện đúng các bước đơn mua duyệt → tạo phiếu → kiểm nhận → QC → put-away; bỏ banner cảnh báo lớn và chuyển thông tin ghi tồn vào phần mô tả ngắn.
- KPI nhỏ gọn đổi theo tab, chỉ đếm các trạng thái có trong API và ghi rõ là kết quả hiện tại; khoảng ngày sai hiển thị `—` thay vì tổng giả. Không có chỉ số “chờ QC” riêng trong list DTO nên không tự suy diễn.
- Bảng là vùng chính: tabs phiếu/đơn, tìm kiếm, filter trạng thái/nhà cung cấp/kho/ngày, số dòng hàng, badge theo trạng thái, hover/selected row và action “Mở phiếu”. API hiện không cung cấp sort hoặc pagination nên không thêm điều khiển giả. List dùng `lineCount` thay cho tổng quantity đa đơn vị để tránh cộng số liệu không cùng đơn vị.
- Chi tiết được chia nhóm thông tin phiếu, sản phẩm/số lượng và lịch sử QC; giữ nguyên thao tác check-in, QC, put-away/xác nhận nhập, hủy phiếu, tạo đơn, gửi duyệt và duyệt đơn cùng validation/API hiện tại. DTO chi tiết không trả phân bổ lot/bin sau khi xác nhận nên không bổ sung dữ liệu suy diễn; lot/bin vẫn được chọn trong luồng xác nhận put-away đang có.
- CSS chỉ thêm scope `.receiving-page`/`receiving-detail-dialog`; responsive có bố cục desktop, tablet và mobile, bảng cuộn ngang có kiểm soát. `npm run build`: **PASS**; `npm run lint`: **PASS**; `git diff --check`: **PASS**. Vite cảnh báo bundle JS **587.11 kB** vượt ngưỡng 500 kB.
- Không thể kiểm tra/chụp trang Receiving đã đăng nhập ở 1440/1366/768/390px vì không có session xác thực và không dùng backend/API để tránh tác động dữ liệu. Build đã xác nhận TypeScript; cần kiểm tra trực quan trong môi trường có tài khoản hợp lệ.
- Chỉ sửa `CommercialWms.Web/src/pages/ReceivingPage.tsx`, CSS scope Receiving trong `CommercialWms.Web/src/index.css` và hồ sơ này. Không thay đổi trang khác, backend, API contract, database, migration, seed hoặc nghiệp vụ.

## Q. 2026-12-15 — Hoàn thiện visual Dashboard

- Dashboard có hero header đậm màu, trạng thái đồng bộ theo kết quả tải API, 8 KPI cards nhiều màu nhấn/icon, chart cột SVG có lưới, trục, legend và tooltip (`title`) theo số chứng từ thực từ API. Chart ghi rõ đây là so sánh tổng số, không phải xu hướng thời gian; trạng thái rỗng/lỗi/loading không dùng số giả.
- Bổ sung thống kê kho (tổng, đang hoạt động, trung tâm, chi nhánh) và danh sách tối đa 4 kho, dựa trên `GET /api/Warehouses` đã giới hạn theo warehouse scope. Hoạt động gần đây lấy 6 giao dịch mới nhất từ Inventory API; số lượng ghi rõ theo đơn vị cơ sở.
- Sidebar dùng SVG icon nội tuyến, active/hover rõ; header thể hiện trang hiện tại và initials theo username. Liên kết Tổng quan trỏ đúng `/dashboard` thay vì `/` vốn chuyển hướng theo trang mặc định; pin cũ lưu bằng `/` được đọc như `/dashboard`. Không đổi route authorization hay API.
- Responsive đã định kiểu cho desktop/tablet/mobile. `npm run build`: **PASS**; `npm run lint`: **PASS**; `git diff --check`: **PASS**. Bundle JS khoảng 569.46 kB, vẫn có cảnh báo Vite vượt 500 kB.
- Đã mở browser ở `/dashboard` desktop 1440px và mobile 390px, nhưng ứng dụng chuyển về Login do chưa có phiên xác thực; API tài khoản demo trả HTTP 500. Ảnh chụp được là màn Login, không phải Dashboard. Không giả lập token/data hoặc khởi động backend để tránh thao tác ngoài phạm vi; vì vậy visual Dashboard với dữ liệu thật và theo từng vai trò vẫn cần kiểm tra khi API/đăng nhập hoạt động.
- Không sửa backend/nghiệp vụ/database, không migration/seed, không commit/push.
- Files thay đổi trong lượt này: `CommercialWms.Web/src/components/Ui.tsx`, `src/layouts/AppLayout.tsx`, `src/pages/DashboardPage.tsx`, `src/index.css` và hồ sơ này.

## T. 2026-12-15 — Tinh chỉnh màu Receiving

- Màu nội dung Receiving được giới hạn trong `.receiving-page`: nút chính/phụ, filter/search, tabs, KPI, workflow, bảng và nhóm chi tiết/QC; nền phụ dùng các sắc xanh-xám nhạt.
- Badge phản ánh trạng thái thật: success cho Accepted/Approved/Pass, warning cho Submitted/partial/Pending, progress cho Checking, danger cho Rejected/Failed/Cancelled và neutral cho Draft/NotApplicable.
- Quy tắc đổi màu Sidebar/Header theo route Receiving đã được gỡ để khôi phục giao diện chung ban đầu. Chỉ đổi màu; giữ nguyên kích thước, bố cục, API, thao tác và nghiệp vụ.
