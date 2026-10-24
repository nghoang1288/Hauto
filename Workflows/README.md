# Workflows Directory

Thư mục chứa các file kịch bản tự động hóa (DSL).

Các file kịch bản mặc định:
- `Skip.txt`: Kịch bản Skip nhiệm vụ chính.
- `Arena.txt`: Kịch bản đấu trường Arena.

Bạn có thể chỉnh sửa trực tiếp nội dung các file `.txt` bằng bất kỳ trình soạn thảo nào (Notepad, VS Code...), hoặc chỉnh sửa từ giao diện cửa sổ **Screenshot** / tab **Settings** trong ứng dụng.

## Cú pháp DSL hỗ trợ

```python
loop:
    scan:
        click("image_name", region=auto, wait=2)
    wait(1)
```

### Các lệnh:
- `click("image", region=auto, wait=1)`: Tìm ảnh và click. Tùy chọn `then_tap=(x,y)` để click tọa độ khác sau khi thấy ảnh. Hỗ trợ jitter chống phát hiện (`random=True/False`, `jitter=4`).
- `until_click("image", region=auto, miss_tap=(x,y), miss_wait=1, wait=2, timeout=15)`: Lặp lại click tọa độ trượt cho đến khi thấy ảnh và click. Tùy chọn `timeout=N` giây để tự động bỏ qua nếu ảnh không xuất hiện.
- `tap(x, y, wait=1)`: Click vào tọa độ cụ thể (tự động thêm jitter micro-delay mô phỏng người thật).
- `swipe(x1, y1, x2, y2, duration=300, wait=1)`: Vuốt từ điểm A sang điểm B.
- `key("back" | "home" | "enter", wait=1)`: Gửi phím cứng Android.
- `text("nội dung", wait=1)`: Nhập văn bản.
- `restart_app("package.name", wait=3)`: Tắt và khởi động lại ứng dụng Android nhanh chóng.
- `mumu_macro("macro_name", speed=1.0)`: Chạy trực tiếp macro MuMu Player (`.mmor`) qua ADB song song trên mọi giả lập mà không phụ thuộc cửa sổ MuMu.
- `wait(giây)`: Chờ số giây chỉ định (hoặc `wait(min, max)` để tạo độ trễ ngẫu nhiên mô phỏng người).
- `status("Nội dung")`: Cập nhật trạng thái hiển thị trên giao diện thiết bị.
- `log("Thông điệp")`: Ghi nhật ký vào hệ thống.
- `if exists("image", region=auto):`: Kiểm tra điều kiện có ảnh hay không.
- `if not_exists("image", region=auto):`: Kiểm tra ảnh không tồn tại.
- `loop:`: Vòng lặp vô tận.
- `loop(N):` hoặc `repeat(N):` hoặc `loop(count=N):`: Vòng lặp giới hạn đúng N lần.
- `break` / `continue`: Điều khiển luồng vòng lặp.

### Tham số vùng tìm kiếm (region):
- `region=auto`: Sử dụng tọa độ crop lưu trong `Images/{image}.meta.json`.
- `region=full`: Quét toàn bộ màn hình.
- `region=(x1, y1, x2, y2)`: Quét trong hình chữ nhật cụ thể.
