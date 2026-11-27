# Backlog

Việc còn treo của TqkRequestLab. Xử lý xong mục nào thì xoá mục đó trong cùng commit.

## [Cao] Xung đột khi file request đang sửa bị đổi bên ngoài

Hiện tại nếu request đang mở có sửa chưa lưu mà file bị đổi trên đĩa (vd `git pull`), app chỉ báo ở thanh trạng thái và giữ bản đang sửa; lưu tiếp sẽ ghi đè bản mới bên ngoài. Cần hộp thoại chọn: giữ bản của tôi / nạp bản trên đĩa / xem khác biệt.

## [Cao] Giao diện sửa environment, biến workspace/folder và secret

Store đã đọc/ghi được (`SaveEnvironment`, `SaveSettings`, `SaveFolderSettings`, `SaveSecrets`) nhưng UI chưa có màn hình sửa; hiện phải sửa file YAML bằng tay. Đổi tên environment hiện giữ nguyên file cũ (`EnvironmentSettings.FilePath`); cần quyết có đổi tên file theo slug mới không.

## [Vừa] Đổi tên, xoá, kéo thả sắp xếp request/folder trong cây

Cần cập nhật `order` (chèn giữa nhờ bước 10) và đổi tên file theo slug khi đổi tên request.

## [Vừa] Header trùng tên và bật/tắt từng header

`headers` đang là mapping nên không cho trùng tên (vd nhiều `Set-Cookie`/`Accept`) và không có cờ tắt tạm. Cân nhắc đổi sang danh sách `{name, value, enabled}` kèm migrate qua `formatVersion`.

## [Vừa] Tab Params cho query string, body multipart/form-data và file

Editor mới có URL thô, body text/json/xml/form-urlencoded.
Importer (cURL `-F`, Postman `formdata`/`file`, Insomnia/HAR/OpenAPI multipart) hiện bỏ qua body loại này kèm lưu ý; làm xong thì nối vào các importer/exporter.

## [Vừa] Import: OAuth2, script và template tag chưa chuyển được

OpenAPI `oauth2`/`openIdConnect` và auth OAuth2 của Postman/Insomnia đang thay bằng Bearer `{{token}}` hoặc kế thừa, kèm lưu ý. Script pre-request/test của Postman và template tag `{% ... %}` của Insomnia giữ nguyên văn bản hoặc bỏ. Làm cùng bước 5 (OAuth2, Jint).

## [Vừa] Export: environment và biến folder ở định dạng không có chỗ chứa

Postman collection, `.http`, HAR, cURL không xuất environment (Postman cần file environment riêng; `.http` cần `http-client.env.json` hoặc settings của REST Client). Biến của folder con mất khi xuất ra định dạng phẳng (HAR, `.http`, cURL); `.http` chỉ giữ biến folder gốc dạng `@name = value`.

## [Thấp] Import: xem trước, chọn định dạng và folder đích

Hiện nút Nhập tự đoán định dạng theo nội dung và ghi thẳng vào folder đang chọn (cURL ghi thẳng request, định dạng khác tạo folder mới theo tên collection). Cần hộp thoại xem trước cây sẽ tạo, cho chọn định dạng khi đoán sai và chọn folder đích. Nhập/Xuất đang là nút trên thanh công cụ, chưa có menu.

## [Thấp] OpenAPI: tham số không bắt buộc

Chỉ query/header bắt buộc được điền sẵn; tham số tuỳ chọn bỏ qua vì header/query chưa có cờ tắt tạm (xem mục header bật/tắt).

## [Vừa] Lưu lịch sử response và cookie jar vào `.trl/`

Kế hoạch mục 4 đã quy định thư mục nhưng chưa ghi gì vào đó; cookie hiện tắt (`UseCookies = false`).

## [Vừa] Màu tô cú pháp AvalonEdit theo theme

Đang dùng định nghĩa `JavaScript` có sẵn: ở theme tối số và link màu xanh đậm, tương phản kém. Cần bộ màu JSON/XML riêng cho Light/Dark và đổi khi đổi theme.

## [Thấp] Nhớ environment đang chọn theo workspace

Hiện mỗi lần mở chọn environment đầu tiên. Lưu vào `.trl/` (cục bộ, không vào git).

## [Thấp] Chuỗi trạng thái đã hiện không dịch lại khi đổi ngôn ngữ

Thông báo ở thanh trạng thái dựng sẵn trong ViewModel nên giữ ngôn ngữ cũ tới lần cập nhật sau; nhãn, nút, tab đều đổi ngay.

## [Thấp] Test UI cho ViewModel

Chưa có test cho `MainViewModel`/`RequestEditorViewModel` (project test đang `net10.0`, không tham chiếu WPF). Kiểm giao diện hiện dựa vào `TqkRequestLab.exe --render-snapshots <dir>`.

## [Thấp] Snapshot trạng thái cửa sổ phóng to

`--render-snapshots` chỉ render cửa sổ thường; phần bù viền khi maximize và Snap Layouts (WM_NCHITTEST trả HTMAXBUTTON) mới kiểm bằng code, chưa có ảnh kiểm.

## [Vừa] Import `.proto` tạo sẵn request gRPC

Kế hoạch mục 6 có nhập `.proto`; chưa làm. Hướng: chép file vào `grpc/protos/` rồi tạo một `*.grpc.yaml` cho mỗi method (body điền bằng `MessageTemplateBuilder`).

## [Vừa] gRPC: kế thừa folder, cache schema, gửi tin nhắn tương tác

- Header/auth của folder chưa gộp vào metadata gRPC (MCP http thì đã gộp header).
- Mỗi lần gửi đều nạp lại descriptor (phân tích `.proto` hoặc gọi reflection); nên cache theo nguồn + thời điểm sửa file.
- Client/bidi streaming gửi hết mảng JSON rồi đóng chiều gửi; chưa có kiểu phiên mở để gõ và gửi từng message, xem phản hồi xen kẽ.

## [Thấp] gRPC: kiểu chưa hỗ trợ trong codec JSON động

`google.protobuf.Any` (cần bảng type) được đối xử như message thường; group của proto2 và extension không hỗ trợ. JSON trả về chỉ có field có trên dây (giống mặc định protoc), chưa có tuỳ chọn in cả giá trị mặc định.

## [Vừa] MCP: tính năng giao thức chưa làm

OAuth cho Streamable HTTP, thông báo tiến độ/log của server, sampling, elicitation, liệt kê resource template, subscribe resource. Form đối số chỉ sinh cho field cấp một; object/array lồng nhau nhập dạng JSON trong ô.

## [Thấp] Tên enum trong ComboBox chưa dịch

Các lựa chọn `Stdio/Http`, `ListTools/CallTool/...`, `Reflection/ProtoFiles` (cũng như `AuthType`, `BodyType` có từ trước) hiện tên hằng tiếng Anh. Cần bảng nhãn UI kèm test phủ đủ giá trị.

## [Thấp] Tách secret khi nhập: còn Insomnia, `.http`, OpenAPI

Mới làm cho HAR, cURL, Postman (`SecretExtractor`). Insomnia v4/v5 và `.http` có thể chứa token/mật khẩu thật; OpenAPI thì thường không.

## [Thấp] Xuất (export) bỏ qua request gRPC/MCP/WebSocket

`WorkspaceImporter.Export` lấy request HTTP, còn GraphQL/SSE xuất thành request HTTP tương đương; gRPC, MCP, WebSocket bị bỏ. Các định dạng đích (Postman, Insomnia...) có hỗ trợ gRPC/WebSocket ở mức khác nhau.

## [Vừa] Import GraphQL/WebSocket thành kind riêng

Postman `body.mode: graphql` và Insomnia `application/graphql` đang nhập thành request HTTP POST JSON (chạy được nhưng không có editor GraphQL);
Insomnia `websocket_request`/`graphql_request` bị bỏ kèm lưu ý. Cần đổi `ImportedFolder.Requests` sang `RequestItem` (kéo theo mọi exporter/flattener)
để nhập thành `kind: graphql`/`kind: websocket`, và xuất ngược lại đúng loại.

## [Thấp] WebSocket/SSE/GraphQL: tính năng chưa làm

- SSE: tự kết nối lại theo `retry` và gửi `Last-Event-ID`; hiện server đóng là dừng.
- GraphQL: subscription qua WebSocket (`graphql-transport-ws`), gợi ý theo đối số/biến/fragment; hiện chỉ gợi ý field của type đang đứng trong, từ khoá và tên type.
- WebSocket: lưu nhiều tin soạn sẵn, ping định kỳ, tự kết nối lại; đổi url/header khi đang kết nối chỉ có tác dụng ở lần sau.
- Chưa có test UI cho các editor mới (xem mục Test UI cho ViewModel).
