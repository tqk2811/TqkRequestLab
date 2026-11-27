# Backlog

Việc còn treo của TqkRequestLab. Xử lý xong mục nào thì xoá mục đó trong cùng commit.

## [Cao] Xung đột khi file request đang sửa bị đổi bên ngoài

Hiện tại nếu request đang mở có sửa chưa lưu mà file bị đổi trên đĩa (vd `git pull`), app chỉ báo ở thanh trạng thái và giữ bản đang sửa; lưu tiếp sẽ ghi đè bản mới bên ngoài. Cần hộp thoại chọn: giữ bản của tôi / nạp bản trên đĩa / xem khác biệt.

## [Cao] Giao diện sửa environment, biến workspace/folder và secret

Store đã đọc/ghi được (`SaveEnvironment`, `SaveSettings`, `SaveFolderSettings`, `SaveSecrets`) nhưng UI chưa có màn hình sửa; hiện phải sửa file YAML bằng tay. Đổi tên environment cũng chưa xử lý (file đặt theo slug tên).

## [Vừa] Đổi tên, xoá, kéo thả sắp xếp request/folder trong cây

Cần cập nhật `order` (chèn giữa nhờ bước 10) và đổi tên file theo slug khi đổi tên request.

## [Vừa] Header trùng tên và bật/tắt từng header

`headers` đang là mapping nên không cho trùng tên (vd nhiều `Set-Cookie`/`Accept`) và không có cờ tắt tạm. Cân nhắc đổi sang danh sách `{name, value, enabled}` kèm migrate qua `formatVersion`.

## [Vừa] Tab Params cho query string, body multipart/form-data và file

Editor mới có URL thô, body text/json/xml/form-urlencoded.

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
