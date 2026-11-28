# Backlog

Việc còn treo của TqkRequestLab. Xử lý xong mục nào thì xoá mục đó trong cùng commit.

## [Vừa] Đổi tên, xoá, kéo thả sắp xếp request/folder trong cây

Cần cập nhật `order` (chèn giữa nhờ bước 10) và đổi tên file theo slug khi đổi tên request.

## [Vừa] Header trùng tên và bật/tắt từng header

`headers` đang là mapping nên không cho trùng tên (vd nhiều `Set-Cookie`/`Accept`) và không có cờ tắt tạm. Cân nhắc đổi sang danh sách `{name, value, enabled}` kèm migrate qua `formatVersion`.

## [Vừa] Tab Params cho query string, body multipart/form-data và file

Editor mới có URL thô, body text/json/xml/form-urlencoded.
Importer (cURL `-F`, Postman `formdata`/`file`, Insomnia/HAR/OpenAPI multipart) hiện bỏ qua body loại này kèm lưu ý; làm xong thì nối vào các importer/exporter.

## [Vừa] Import: OAuth2, script và template tag chưa chuyển được

OpenAPI `oauth2`/`openIdConnect` và auth OAuth2 của Postman/Insomnia đang thay bằng Bearer `{{token}}` hoặc kế thừa, kèm lưu ý. Script pre-request/test của Postman và template tag `{% ... %}` của Insomnia giữ nguyên văn bản hoặc bỏ. Bước 5 đã có `auth.type: oauth2` và `scripts.preRequest/test` (API `trl.*`), nên giờ có thể map: OAuth2 client credentials/authorization code sang `oauth2`, script Postman `pm.*` dịch phần đơn giản (`pm.environment/variables`, `pm.test`, `pm.expect`, `pm.response`) sang `trl.*`.

## [Vừa] OAuth2: kiểu cấp và tình huống chưa làm

Chưa có password grant, implicit, device code, `client_secret_post`/JWT client assertion, PKCE tắt được cho server cũ, audience/resource. Token chỉ refresh khi gửi request; kết nối WebSocket đang mở không tự đổi token. CLI mặc định không mở trình duyệt (chỉ dùng token đã lưu/refresh được, `--interactive` để cho phép); chưa có cách nạp token sẵn cho CI ngoài việc chép `.trl/oauth2-tokens.json`. Token lưu dạng rõ trong `.trl/oauth2-tokens.json` (đã gitignore); cân nhắc DPAPI.

## [Vừa] Script: API còn thiếu

Chưa có gửi request phụ trong script (`trl.sendRequest`), không `await`/Promise, chưa đọc/ghi environment bền vững (biến `trl.variables.set` chỉ sống trong phiên app hoặc một lượt chạy collection, chưa có chỗ xem/xoá trong UI), chưa có script cấp folder/workspace, chưa có thư viện (crypto, base64 tiện dụng). Màu tô cú pháp JS theme tối chung vấn đề với mục AvalonEdit.

## [Vừa] MCP server nhúng: phần chưa làm

`rename_folder` chỉ đổi tên hiển thị (thư mục và đường dẫn request giữ nguyên); chưa có tool đổi tên/di chuyển/sắp xếp request (chung với mục đổi tên, kéo thả trong cây). Request WebSocket không gửi được qua MCP. `get_last_response` chỉ nhớ trong phiên app (chung với mục lưu lịch sử response). AI sửa biến trong lúc cửa sổ Variables đang mở thì bấm Save ở cửa sổ đó sẽ ghi đè thay đổi của AI. Chưa có tool git pull/push, chưa có MCP resources/prompts, nút chép cấu hình mới có lệnh `claude mcp add` (chưa có mẫu JSON cho Claude Desktop/client khác). Đổi cổng/token thì server khởi động lại, phiên MCP đang mở bị ngắt. `git_commit` một file được rename trong working tree kéo theo tên cũ (để commit xoá nó) mà không kiểm tên cũ có nằm trong workspace không (hiếm: chỉ khi git nhận rename từ ngoài vào trong thư mục workspace).

## [Thấp] Test cho phần MCP trong WPF

`McpWorkspaceController`/`MainViewModel.Mcp.cs` (đưa về UI thread, nạp lại cây, hỏi xung đột khi editor đang sửa đúng file AI ghi) và `McpChangeApprover` chưa có test tự động; project test không tham chiếu WPF nên mới test được phần thư viện `TqkRequestLab.McpHost` với controller giả. Cần test UI hoặc tách thêm logic khỏi ViewModel. Các phần chưa có test vì lý do này: chặn sửa khi hộp thoại xung đột đang mở, gửi qua MCP không đè response khi giao diện đang Send, bỏ `_lastResults` của request đã xoá (dọn trong `Reload`), `McpWorkspaceController.Close` lúc thoát app; `McpHostServer` tự dừng khi Dispose chạy giữa lúc Start (race, chưa dựng được test ổn định).

## [Thấp] Runner/CLI: tuỳ chọn còn thiếu

Runner chưa có lặp nhiều lần/data file (CSV/JSON), delay giữa request, chọn từng request để chạy; WebSocket/SSE trong runner chạy tới khi hết `RequestTimeout` (CLI `--timeout`, mặc định 30 giây). CLI chưa có `--var name=value`, reporter HTML, và chưa đóng gói thành dotnet tool.

## [Vừa] Git trong app: phần chưa làm

Push/pull chỉ hỗ trợ HTTPS qua credential helper của máy (`git credential fill`, GCM trên Windows); remote SSH không dùng được với LibGit2Sharp (cần ssh agent/libssh2 build riêng hoặc gọi `git` CLI). Pull gặp xung đột chỉ báo lỗi, phải giải ngoài app. Chưa có đổi/tạo nhánh, stash, xem lịch sử, stage từng hunk, đặt upstream cho nhánh mới (nhánh chưa có upstream không push được).

## [Thấp] Test UI cho cửa sổ chạy collection, git và đổi job tiến trình

`RunnerViewModel`, `GitViewModel` (hoãn dispose khi đang pull/push), `EnvironmentEditorViewModel`, hộp thoại xung đột file, `ShellBrowserLauncher`/`ChildProcessJob.StartOutsideJob` (trình duyệt OAuth2 không bị giết khi đóng app) và việc editor WebSocket bắt kịp phiên đóng ngay sau khi kết nối chưa có test tự động vì project test không tham chiếu project WPF; hiện chỉ kiểm bằng snapshot/tay.

## [Vừa] Export: environment và biến folder ở định dạng không có chỗ chứa

Postman collection, `.http`, HAR, cURL không xuất environment (Postman cần file environment riêng; `.http` cần `http-client.env.json` hoặc settings của REST Client). Biến của folder con mất khi xuất ra định dạng phẳng (HAR, `.http`, cURL); `.http` chỉ giữ biến folder gốc dạng `@name = value`.

## [Thấp] Import: xem trước, chọn định dạng và folder đích

Hiện nút Nhập tự đoán định dạng theo nội dung và ghi thẳng vào folder đang chọn (cURL ghi thẳng request, định dạng khác tạo folder mới theo tên collection). Cần hộp thoại xem trước cây sẽ tạo, cho chọn định dạng khi đoán sai và chọn folder đích. Nhập/Xuất đang là nút trên thanh công cụ, chưa có menu.

## [Thấp] OpenAPI: tham số không bắt buộc

Chỉ query/header bắt buộc được điền sẵn; tham số tuỳ chọn bỏ qua vì header/query chưa có cờ tắt tạm (xem mục header bật/tắt).

## [Vừa] Lưu lịch sử response và cookie jar vào `.trl/`

Kế hoạch mục 4 đã quy định thư mục nhưng chưa ghi gì vào đó; cookie hiện tắt (`UseCookies = false`).

## [Vừa] Màu tô cú pháp AvalonEdit theo theme

Đang dùng định nghĩa `JavaScript` có sẵn: ở theme tối số và link màu xanh đậm, tương phản kém. Cần bộ màu JSON/XML riêng cho Light/Dark và đổi khi đổi theme. Định nghĩa `Patch` (diff trong cửa sổ git và hộp thoại xung đột file) cũng vậy: dòng `---`/`+++` đỏ/xanh đậm khó đọc trên nền tối.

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
