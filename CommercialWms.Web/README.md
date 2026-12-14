# Commercial WMS Web

Frontend quản trị kho bằng React, TypeScript và Vite. Giao diện đọc dữ liệu thật từ CommercialWms.Api; không dùng dữ liệu mẫu thay cho API.

## Công nghệ

- React 19
- TypeScript 7
- Vite 6
- React Router 7
- npm

## Chạy local

Mở hai terminal tại thư mục workspace:

```powershell
Set-Location .\CommercialWms.Api
dotnet run --launch-profile http
```

```powershell
Set-Location .\CommercialWms.Web
npm install
npm run dev
```

Vite chuyển tiếp các request `/api` tới `http://localhost:5206`. Nếu API chạy ở địa chỉ khác, cập nhật `server.proxy['/api'].target` trong `vite.config.ts`. Backend cần được cấu hình kết nối SQL Server riêng; frontend không chứa connection string.

## Kiểm tra

```powershell
npm run lint
npm run build
```

## Màn hình và API

- Tổng quan: số lượng thực tế từ Categories, Brands, Products và Suppliers.
- Danh mục: xem, tìm kiếm, lọc, thêm, sửa, xóa.
- Thương hiệu: xem, tìm kiếm, lọc, thêm, sửa, xóa.
- Sản phẩm: xem, tìm kiếm, lọc theo danh mục/trạng thái, thêm, sửa, xóa.
- Nhà cung cấp: xem, tìm kiếm, lọc, thêm, sửa và kích hoạt/ngừng hoạt động; không có API xóa nhà cung cấp.
- Chi tiết nhà cung cấp: quản lý Supplier Contacts và Supplier Products theo các endpoint hiện có.
- Yêu cầu kho: tạo bản nháp, gửi duyệt, xem chi tiết/lịch sử, xử lý duyệt/từ chối và phản hồi điều chuyển theo quyền.
- Thông báo: xem thông báo riêng của tài khoản, đánh dấu đã đọc hoặc đọc tất cả.
- Nhập hàng: Purchase Order → Goods Receipt → check-in → QC; mỗi lần kiểm tra được lưu lịch sử riêng, số lượng chờ xử lý được hiển thị, put-away có thể chia một dòng qua nhiều lô/vị trí và chỉ lượng chấp nhận đã qua QC mới được ghi tăng tồn.
- Xuất hàng: đơn bán phải được Admin duyệt, giữ hàng khi bắt đầu soạn, QC theo từng dòng và ghi nhận số lượng thực xuất riêng với dự kiến; chỉ lượng thực xuất của dòng QC đạt mới ghi `Issue`, phần chưa xuất tiếp tục được giữ chỗ và xác nhận đã giao không ghi giảm tồn lần nữa.
- Xuất hàng ngoài: tạo phiếu nháp theo lô/vị trí, Admin duyệt, kho giữ hàng khi soạn, lưu lượng dự kiến/QC đạt/thực xuất riêng cho từng dòng và lịch sử QC; chỉ lượng thực xuất được ghi `Issue`, còn lượng chưa xuất sẽ được giải phóng khỏi giữ chỗ.
- Tồn kho và báo cáo: dùng API hiện tại; quyền thao tác nghiệp vụ được kiểm tra phía backend theo vai trò và kho được phân công.
- Cài đặt: đang phát triển.

## Đăng nhập và quản trị

API yêu cầu JWT bearer token cho mọi endpoint ngoại trừ đăng nhập và khởi tạo Admin lần đầu. Token chỉ được giữ trong `sessionStorage` của tab trình duyệt và tự bị loại bỏ khi phiên hết hạn hoặc người dùng đăng xuất.

1. Cấu hình `Authentication:Jwt:SigningKey` và `Authentication:BootstrapKey` bằng User Secrets như hướng dẫn ở README gốc.
2. Mở giao diện, chọn **Khởi tạo Admin lần đầu** và nhập bootstrap key; thao tác này chỉ thành công một lần.
3. Admin đăng nhập, vào **Quản trị hệ thống** để tạo hồ sơ nhân viên, tài khoản và phân công nhân viên theo kho.
4. Phân loại một kho là **Kho tổng** trước khi gán các kho con. Mỗi kho con cần chọn kho tổng đang hoạt động.
5. Người được gán vai trò Quản lý kho tại kho con có thể tạo yêu cầu nhập/xuất; Admin xử lý yêu cầu. Admin tạo điều chuyển, quản lý kho nguồn có thể từ chối nhưng phải ghi lý do.

API quản trị nằm dưới `/api/admin/employees`, `/api/admin/users` và `/api/admin/warehouses`. Quyền Admin được xác thực ở backend; màn hình chỉ là lớp trải nghiệm người dùng.

API yêu cầu nằm dưới `/api/requests`; thông báo nằm dưới `/api/notifications`. Duyệt hoặc bắt đầu xử lý Request chỉ thay đổi trạng thái workflow, **không** ghi nhận xuất/nhận tồn kho. API xuất ngoài nằm dưới `/api/external-dispatches`; trạng thái giao hàng không tạo ledger posting bổ sung.

API hiện chưa cung cấp endpoint tra cứu Countries hoặc Manufacturers. Vì vậy, các biểu mẫu liên quan yêu cầu nhập `CountryId` hoặc `ManufacturerId` đã tồn tại; không tự tạo danh sách giả.

Các thao tác ghi chỉ được gửi khi người dùng chủ động submit biểu mẫu hoặc xác nhận thao tác trong giao diện.
