# TqkRequestLab — Kế hoạch

Ứng dụng desktop C# để test request (lấy cảm hứng từ Insomnia), chạy offline, không cần tài khoản.
Dự án của người dùng lưu thành thư mục file văn bản để quản lý bằng git.

## 1. Mục tiêu

- Không tài khoản, không cloud sync: mọi dữ liệu nằm trong thư mục workspace do người dùng chọn.
- Workspace là các file YAML dễ đọc, diff gọn, merge ít xung đột, push git được.
- Hỗ trợ nhiều kiểu request: HTTP/REST, GraphQL, WebSocket, SSE, gRPC, MCP.
- Import/export các chuẩn phổ biến: OpenAPI, Postman, Insomnia, HAR, cURL, `.http`, `.proto`.

## 2. Các quyết định cần chốt

| # | Câu hỏi | Đề xuất mặc định |
|---|---|---|
| 1 | UI: WPF hay WinUI 3 | WPF (.NET 10), MVVM với CommunityToolkit.Mvvm |
| 2 | Editor body/response | AvalonEdit giai đoạn đầu; cân nhắc Monaco qua WebView2 sau |
| 3 | Định dạng workspace | Định dạng riêng (mục 4), import/export Insomnia v5 |
| 4 | Phạm vi giai đoạn 1 | HTTP + môi trường/biến + import OpenAPI |

## 3. Cấu trúc repo

```
TqkRequestLab/
  docs/
  README.md
  .gitignore
  .gitattributes
  src/
    TqkRequestLab.sln
    TqkRequestLab.Core/                 model, biến {{var}}, interface IRequestExecutor
    TqkRequestLab.Storage/              đọc/ghi YAML, theo dõi file thay đổi
    TqkRequestLab.Protocols.Http/       HTTP/REST, GraphQL, SSE
    TqkRequestLab.Protocols.WebSocket/
    TqkRequestLab.Protocols.Grpc/
    TqkRequestLab.Protocols.Mcp/
    TqkRequestLab.Importers/            OpenAPI, Postman, Insomnia, HAR, cURL, .http
    TqkRequestLab.Wpf/                  giao diện
    TqkRequestLab.Tests/
```

- Mỗi giao thức là một project cài `IRequestExecutor`; thêm loại request mới không phải sửa Core.
- Core không phụ thuộc UI, để sau này có thể làm thêm bản CLI chạy collection trong CI.

## 4. Định dạng workspace

```
MyApi/
  workspace.yaml              tên, formatVersion, cài đặt chung
  environments/
    dev.yaml
    prod.yaml
  .secrets.local.yaml         token, mật khẩu; tự thêm vào .gitignore
  requests/
    users/
      _folder.yaml            auth/header kế thừa cho cả folder
      get-user.req.yaml
      create-user.req.yaml
  grpc/
    protos/*.proto
    say-hello.grpc.yaml
  mcp/
    local-server.mcp.yaml
```

Quy ước:

- Mỗi request một file; tên file là slug của tên request.
- Thứ tự trong folder lưu bằng trường `order` trong file, không dựa vào tên.
- Ghi key theo thứ tự cố định, không ghi timestamp hay ID ngẫu nhiên để diff ổn định.
- Lịch sử response và cookie jar lưu trong `.trl/` (bị `.gitignore`), không vào git.
- Biến: `{{name}}`, thứ tự ưu tiên: request > folder > environment > workspace; secret lấy từ `.secrets.local.yaml`.
- `formatVersion` trong `workspace.yaml` để migrate khi đổi định dạng.
- Đuôi file theo loại: `*.req.yaml` (http), `*.grpc.yaml`, `*.mcp.yaml`, `*.ws.yaml` (websocket), `*.sse.yaml` (sse), `*.gql.yaml` (graphql). Request gRPC/MCP đặt được trong mọi folder của `requests/`;
  thư mục `grpc/` và `mcp/` ở gốc hiện trong cây như folder con của gốc (`grpc/protos/` không phải folder request).
  Tạo mới khi đang chọn gốc thì gRPC vào `grpc/`, MCP vào `mcp/`.
- Import đưa mật khẩu, token, API key, header `Authorization`/`Cookie` vào `.secrets.local.yaml` và thay bằng `{{biến}}`.

Ví dụ `get-user.req.yaml`:

```yaml
kind: http
name: Get user
order: 10
method: GET
url: "{{baseUrl}}/users/{{userId}}"
headers:
  Accept: application/json
auth:
  type: bearer
  token: "{{token}}"
```

## 5. Giao thức và thư viện

| Loại | Thư viện / cách làm |
|---|---|
| HTTP/REST (1.1/2/3) | `HttpClient` + `SocketsHttpHandler`; đo thời gian, xem raw request/response |
| GraphQL | `HttpClient`; introspection lấy schema để gợi ý |
| SSE | `HttpClient` đọc stream |
| WebSocket | `ClientWebSocket`; log tin nhắn gửi/nhận |
| gRPC | `Grpc.Net.Client`; nạp `.proto` lúc chạy (`protobuf-net.Reflection`) hoặc Server Reflection; message động qua descriptor; unary + 3 kiểu stream |
| MCP | SDK chính thức `ModelContextProtocol`; transport stdio và Streamable HTTP; liệt kê/gọi tools, resources, prompts |
| Socket.IO (tùy chọn) | `SocketIOClient` |

Xác thực: None, Basic, Bearer, API key, OAuth2 (client credentials, authorization code + PKCE), Digest (sau).

## 6. Import / export

| Định dạng | Import | Export | Thư viện |
|---|---|---|---|
| OpenAPI 2 / 3.0 / 3.1 | Có | Sau | `Microsoft.OpenApi` + `Microsoft.OpenApi.YamlReader` 3.x |
| Postman Collection v2.1 | Có | Có | JSON |
| Insomnia v4 (JSON) / v5 (YAML) | Có | Có | JSON / YamlDotNet |
| HAR | Có | Có | JSON |
| cURL | Dán để tạo request | Copy as cURL | Tự parse |
| `.http` (VS/JetBrains) | Có | Có | Tự parse |
| `.proto` | Có (gRPC) | — | `protobuf-net.Reflection` |

## 7. Giao diện chính

- Trái: cây workspace (folder/request), tìm kiếm, kéo thả sắp xếp.
- Giữa: editor request theo tab (URL, params, headers, body, auth, script).
- Phải: response (status, thời gian, kích thước, body có highlight/format, headers, cookies, timeline).
- Thanh trên: chọn environment, nút Send (Ctrl+Enter).
- Theo dõi file thay đổi bên ngoài (vd sau `git pull`) để tự nạp lại.

## 8. Lộ trình

1. **Nền tảng**: solution, Core, Storage YAML, environment/biến, HTTP executor, UI cơ bản. Test cho Storage và thay biến.
2. **Import**: OpenAPI, cURL, Postman, Insomnia, HAR, `.http`.
3. **gRPC và MCP**.
4. **WebSocket, SSE, GraphQL**.
5. **Nâng cao**: OAuth2, script pre-request/test (Jint chạy JS), chạy cả collection, CLI, tích hợp git trong app (LibGit2Sharp).

## 9. Rủi ro

- gRPC động (không sinh code) là phần khó nhất; cần thử sớm một prototype.
- MCP SDK còn thay đổi nhanh; cô lập trong một project riêng.
- Merge conflict trong YAML: giữ mỗi request một file và key ổn định để giảm thiểu.
- Secret lỡ commit: app luôn đảm bảo `.secrets.local.yaml` và `.trl/` có trong `.gitignore`.
