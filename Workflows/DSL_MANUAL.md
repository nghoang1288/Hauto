# SỔ TAY HƯỚNG DẪN CHI TIẾT NGÔN NGỮ KỊCH BẢN (DSL) H-AUTO

H-Auto DSL là ngôn ngữ kịch bản tự động hóa mô phỏng thao tác người dùng trên thiết bị Android / Giả lập (LDPlayer, MuMu Player, Nox, v.v.). Ngôn ngữ được thiết kế theo cú pháp Python hiện đại: **dễ đọc, dễ viết, phân tách khối bằng thụt lề (indentation)** và tích hợp sẵn các công nghệ:
- **Zero-Stale Protection**: Tự động ngắt quét khi có click để chụp ảnh mới, tránh click đè lên ảnh cũ.
- **Human Emulation**: Tự động thêm độ trễ phản xạ tự nhiên (30-80ms) và rung lắc ngẫu nhiên tọa độ (Human Jitter ±4px) để chống phát hiện bot.
- **Pyramid Search**: Tối ưu tốc độ nhận diện ảnh nhanh gấp 5-10 lần, tiết kiệm 90% RAM.
- **MuMu Macro Native Runner**: Chạy trực tiếp kịch bản macro `.mmor` của MuMu Player trên mọi giả lập qua ADB.

---

## 1. Cấu Trúc Khối Lệnh (Block Statements)

### 1.1. Vòng lặp vô tận (`loop:` hoặc `while True:`)
Dùng cho kịch bản chạy liên tục không ngừng (cho đến khi người dùng ấn nút Dừng trên giao diện).
```python
loop:
    scan:
        click("btn_attack", wait=1)
    wait(1)
```

---

### 1.2. Vòng lặp giới hạn số lần (`loop(N):` hoặc `repeat(N):`)
Lặp lại đúng số lần chỉ định rồi tiếp tục thực hiện các lệnh tiếp theo phía dưới.
- **Cú pháp**: `loop(N):` hoặc `repeat(N):` hoặc `loop(count=N):`
- **Ví dụ**: Cày phó bản đúng 10 lần rồi dừng hoặc chuyển sang nhiệm vụ khác:
```python
status("Bắt đầu cày 10 trận")
loop(10):
    click("btn_start_match", wait=3)
    until_click("btn_victory", timeout=120)
    click("btn_next", wait=2)
status("Hoàn thành 10 trận!")
```

---

### 1.3. Khối quét màn hình (`scan:`)
Khối quan trọng nhất trong H-Auto. Khi vào khối `scan:`, app sẽ:
1. Chụp 1 ảnh màn hình thiết bị (Zero-allocation Mat qua framebuffer ADB).
2. Lần lượt kiểm tra các lệnh click / điều kiện bên trong theo thứ tự từ trên xuống dưới.
3. **Cơ chế Zero-Stale**: Ngay khi **bất kỳ lệnh thao tác nào** (`click`, `tap`, `swipe`, `key`, v.v.) được thực hiện thành công, app sẽ **lập tức thoát khỏi khối `scan:` hiện tại** để chụp ảnh mới. Điều này đảm bảo không bao giờ click nhầm vào các ảnh phía sau khi giao diện game đã thay đổi!

```python
loop:
    scan:
        click("btn_skip", region=auto, wait=1)
        click("btn_confirm", region=auto, wait=1)
        click("btn_close_popup", region=auto, wait=1)
    wait(0.5)
```

---

### 1.4. Điều kiện rẽ nhánh (`if exists(...)` và `if not_exists(...)`)
Kiểm tra xem một hình ảnh có đang hiển thị trên màn hình hay không.
- **`if exists("image", region=auto, percent=0.9):`**: Nếu tìm thấy ảnh.
- **`if not_exists("image", region=auto):`** (hoặc `if not exists("image"):`): Nếu không thấy ảnh.
- **Đặc biệt**: Khi `if exists(...)` tìm thấy ảnh, tọa độ tâm ảnh sẽ được ghi nhớ tạm thời. Bạn có thể gọi ngay lệnh `tap()` không cần tọa độ để click vào ảnh đó!

```python
scan:
    if exists("icon_chest", region=auto):
        status("Phát hiện rương báu!")
        tap() # Tự động click vào vị trí rương vừa tìm thấy
        wait(1)
        click("btn_open", wait=2)

    if not_exists("icon_in_battle"):
        status("Đã ra khỏi trận đấu")
```

---

### 1.5. Lệnh điều khiển luồng (`break` và `continue`)
- `break`: Lập tức thoát khỏi vòng lặp `loop:` hoặc `loop(N):` gần nhất.
- `continue`: Bỏ qua các lệnh còn lại trong vòng lặp và chuyển sang lượt lặp tiếp theo.

```python
loop:
    scan:
        if exists("icon_boss_defeated"):
            status("Boss đã chết, dừng kịch bản")
            break
        click("btn_attack", wait=1)
```

---

## 2. Nhóm Lệnh Tìm Ảnh & Click (Image Matching)

### 2.1. Lệnh `click(...)` / `click_image(...)`
Tìm kiếm ảnh trên màn hình, nếu thấy thì thực hiện click vào ảnh (hoặc click vào tọa độ kèm theo).

#### Cú pháp:
`click(image, region=auto, percent=0.9, offset=(dx,dy), tap=(x,y), then_tap=(x,y), wait=1, random=True, jitter=4, human_delay=True)`

#### Bảng tham số:
| Tham số | Kiểu dữ liệu | Mặc định | Ý nghĩa & Mô tả |
| :--- | :--- | :--- | :--- |
| `image` (bắt buộc) | Chuỗi (`"tên_ảnh"`) | — | Tên file ảnh trong thư mục `Images/` (không cần đuôi `.png`). |
| `region` | `auto` \| `full` \| `(x1,y1,x2,y2)` | `auto` | Vùng tìm kiếm: `auto` dùng crop metadata, `full` quét cả màn hình, hoặc tọa độ hộp chữ nhật. |
| `percent` | Số thực (`0.5` – `1.0`) | `0.9` | Độ tương đồng hình ảnh (90%). Giảm xuống `0.8` nếu game có hiệu ứng đổ bóng / mờ. |
| `offset` | Cặp số `(dx, dy)` | `(0, 0)` | Độ lệch tương đối từ tâm ảnh tìm thấy (ví dụ: `offset=(700, 40)` để click vào nút Mua nằm ở bên phải của icon vật phẩm). |
| `tap` | Cặp số `(x, y)` | Vị trí ảnh | Thay vì click vào tâm ảnh tìm thấy, click vào tọa độ `(x, y)` này khi thấy ảnh xuất hiện. |
| `then_tap` | Cặp số `(x, y)` | Không | Tọa độ click bồi thêm ngay sau cú click đầu tiên (rất tiện cho các popup "Bạn có chắc chắn? -> Xác nhận"). |
| `wait` | Số giây | `0` | Thời gian dừng nghỉ sau khi click xong (ví dụ: `wait=2`). |
| `random` | `True` \| `False` | `True` | Bật/tắt rung lắc vị trí click ngẫu nhiên mô phỏng ngón tay người. |
| `jitter` | Số nguyên (pixel) | `4` | Biên độ lệch ngẫu nhiên tối đa (ví dụ `jitter=6` nghĩa là ngẫu nhiên từ -6px đến +6px). |
| `jitter_x`, `jitter_y` | Số nguyên (pixel) | Theo `jitter` | Chỉnh riêng biên độ lệch theo trục ngang hoặc trục dọc. |
| `human_delay` | `True` \| `False` | `True` | Tạo độ trễ phản xạ người thật (30ms – 80ms) trước khi chạm màn hình. |
| `min_delay`, `max_delay` | Số nguyên (ms) | `30`, `80` | Khoảng thời gian trễ phản xạ tùy chỉnh. |

#### Các ví dụ thực tế:
```python
# 1. Click cơ bản vùng auto
click("btn_play", wait=2)

# 2. Click toàn màn hình với độ tin cậy 85%
click("icon_gold", region=full, percent=0.85, wait=1)

# 3. Khi thấy ảnh "popup_warning", click vào nút OK ở tọa độ (540, 720)
click("popup_warning", tap=(540, 720), wait=1.5)

# 4. Thấy ảnh "btn_buy", click vào ảnh, sau đó click tiếp xác nhận ở (800, 600)
click("btn_buy", then_tap=(800, 600), wait=2)

# 5. Click chính xác tuyệt đối không lệch pixel (dành cho nút bấm siêu nhỏ)
click("btn_tiny_close", random=False, human_delay=False, wait=0.5)
```

---

### 2.2. Lệnh `until_click(...)`
Lặp lại thao tác click trượt liên tục cho đến khi **xuất hiện hình ảnh mục tiêu** thì click vào ảnh và dừng lại. Thường dùng để:
- Vượt qua các đoạn hội thoại dài (click liên tục vào màn hình để tua nhanh thoại).
- Chờ màn hình tải dữ liệu (Loading) hoặc chờ đối thủ ra đòn.

#### Cú pháp:
`until_click(image, region=auto, miss_tap=(x,y), miss_wait=1, wait=2, timeout=0)`

#### Bảng tham số:
| Tham số | Kiểu dữ liệu | Mặc định | Ý nghĩa & Mô tả |
| :--- | :--- | :--- | :--- |
| `image` (bắt buộc) | Chuỗi (`"tên_ảnh"`) | — | Ảnh mục tiêu cần chờ đợi. |
| `miss_tap` | Cặp số `(x, y)` | Không | Tọa độ click liên tục trong lúc chưa tìm thấy ảnh. |
| `miss_wait` | Số giây | `0` | Thời gian nghỉ giữa các lần click trượt `miss_tap`. |
| `wait` | Số giây | `0` | Thời gian nghỉ sau khi đã thấy ảnh và click thành công. |
| `timeout` | Số giây | `0` (vô hạn) | Giới hạn thời gian chờ tối đa. Nếu sau N giây vẫn không thấy ảnh thì tự động bỏ qua để chống treo kịch bản. |
| `percent` | Số thực | `0.9` | Ngưỡng tương đồng ảnh. |

#### Ví dụ thực tế:
```python
# Tua hội thoại: Click liên tục vào giữa màn hình (960, 540) mỗi 0.8s cho đến khi thấy nút "Chấp nhận"
until_click("btn_accept_quest", miss_tap=(960, 540), miss_wait=0.8, wait=1.5)

# Chờ trận đấu kết thúc tối đa 90 giây:
until_click("btn_victory", timeout=90, wait=2)
```

---

## 3. Nhóm Lệnh Thao Tác Vật Lý (Physical Interactions)

### 3.1. Chạm tọa độ (`tap`)
Gửi lệnh click tọa độ trực tiếp qua ADB.
- `tap(x, y, wait=1)`: Chạm vào tọa độ `x, y`.
- `tap((x, y), wait=1)`: Dạng tuple.
- `tap(wait=1)`: Không cần tọa độ nếu đứng ngay sau `if exists(...)`.
- `tap(offset=(dx, dy), wait=1)`: Chạm lệch tương đối từ vị trí ảnh tìm thấy gần nhất.
- Hỗ trợ các tham số: `then_tap=(x,y)`, `random=True`, `jitter=4`, `human_delay=True`, `min_delay=30`, `max_delay=80`.

```python
tap(450, 800, wait=1)
tap(500, 600, jitter=8, wait=2) # Jitter rộng ±8px
```

---

### 3.2. Vuốt màn hình (`swipe`)
Thực hiện thao tác vuốt trượt từ điểm bắt đầu đến điểm kết thúc.
- **Cú pháp**: `swipe(x1, y1, x2, y2, duration=300, wait=1)` hoặc `swipe((x1,y1), (x2,y2), duration=300)`
- **Tham số**:
  - `x1, y1`: Tọa độ bắt đầu.
  - `x2, y2`: Tọa độ kết thúc.
  - `duration` (hoặc `speed`): Thời gian vuốt tính bằng mili-giây (mặc định: `300ms`). Muốn vuốt nhanh để lướt trang thì để `150`, muốn kéo thả chậm thì để `800`.
  - `random`: Tự động rung lắc tọa độ điểm đầu và cuối để hành động tự nhiên.

```python
# Vuốt cuộn danh sách từ dưới lên trên:
swipe(600, 800, 600, 200, duration=350, wait=1.5)

# Kéo thả vật phẩm từ ô A sang ô B:
swipe(300, 400, 800, 400, duration=800, wait=1)
```

---

### 3.3. Phím cứng Android (`key` hoặc `press_key`)
Gửi sự kiện phím điều hướng Android.
- **Cú pháp**: `key("tên_phím", wait=1)` hoặc mã số `key(4)`
- **Các tên phím hỗ trợ**:
  - `"back"` (Quay lại - Back, mã 4)
  - `"home"` (Trang chủ - Home, mã 3)
  - `"recent"` / `"menu"` / `"app_switch"` (Danh sách app gần đây, mã 187)
  - `"enter"` (Phím Enter, mã 66)
  - `"del"` / `"backspace"` (Xóa lùi, mã 67)
  - `"tab"` (Phím Tab, mã 61)
  - `"escape"` (Phím Esc, mã 111)
  - `"space"` (Dấu cách Space, mã 62)
  - `"volume_up"`, `"volume_down"`, `"power"`

```python
key("back", wait=1)
key("home", wait=2)
```

---

### 3.4. Nhập văn bản (`text` hoặc `input`)
Gửi chuỗi ký tự vào ô đang trỏ chuột / bàn phím.
- **Cú pháp**: `text("nội dung cần gõ", wait=1)`

```python
click("input_username", wait=1)
text("my_game_account", wait=1)
key("tab", wait=0.5)
text("my_secret_pass", wait=1)
key("enter", wait=2)
```

---

## 4. Nhóm Lệnh Thời Gian & Điều Khiển Giao Diện

### 4.1. Lệnh dừng nghỉ (`wait` hoặc `sleep`)
- **Dừng cố định**: `wait(2)` hoặc `wait(0.5)` (dừng đúng số giây).
- **Dừng ngẫu nhiên chống ban (Random Wait)**: `wait(min, max)` hoặc `random_wait(min, max)`
  - App sẽ chọn ngẫu nhiên một khoảng thời gian giữa `min` và `max` giây. Giúp kịch bản không bị máy chủ game phát hiện là máy móc lặp đi lặp lại.

```python
wait(1.5)
wait(2, 5) # Nghỉ ngẫu nhiên từ 2 đến 5 giây
```

---

### 4.2. Cập nhật trạng thái giao diện (`status`)
Hiển thị dòng chữ trạng thái trực tiếp lên cột **Status** của thiết bị trên cửa sổ chính H-Auto. Giúp bạn nhìn vào là biết từng tab giả lập đang chạy đến bước nào.
- **Cú pháp**: `status("Nội dung thông báo")`

```python
status("Đang nhận quà hàng ngày...")
```

---

### 4.3. Ghi nhật ký hệ thống (`log` hoặc `print`)
Ghi thông điệp ra file log hệ thống và hiển thị trên thanh trạng thái.
- **Cú pháp**: `log("Thông điệp")` hoặc `print("Thông điệp")`

```python
log("Vòng lặp số 5 hoàn thành thành công")
```

---

## 5. Nhóm Lệnh Nâng Cao & Tích Hợp Hệ Thống

### 5.1. Khởi động lại ứng dụng Android (`restart_app`)
Tự động cưỡng chế tắt ứng dụng (`am force-stop`) và mở lại ứng dụng sạch sẽ từ đầu thông qua Android Intent Launcher. Rất hữu ích khi game bị văng, treo, mất kết nối mạng hoặc sau khi hoàn thành 1 chu kỳ cày cuốc.
- **Cú pháp**: `restart_app("package.name", wait=3)`
- **Tham số**:
  - `package.name`: Tên package ứng dụng Android (ví dụ: `"com.nexon.bluearchive"`).
  - `wait`: Số giây chờ sau khi khởi động app (mặc định: `3s`).

```python
restart_app("com.supercell.clashofclans", wait=5)
status("Game đã khởi động lại, tiếp tục quét")
```

---

### 5.2. Chạy Macro MuMu Player (`mumu_macro`)
Chạy trực tiếp file macro ghi hình (`.mmor`) của MuMu Player.
- **Cú pháp**: `mumu_macro("tên_macro", speed=1.0, random=True, jitter=3, wait=1)`
- **Tham số**:
  - `tên_macro`: Tên kịch bản (không cần đuôi `.mmor`). File có thể đặt trong thư mục macro MuMu (`%APPDATA%\Netease\MuMuPlayerGlobal\data\gameScript`) hoặc thư mục `Macros/` của H-Auto.
  - `speed`: Tốc độ phát lại (mặc định `1.0`, có thể chỉnh `1.5` để tăng tốc 50%, hoặc `2.0` để gấp đôi).
  - `random`: Tự động thêm độ lệch tay người ngẫu nhiên.
  - `jitter`: Độ lệch tối đa (pixel, mặc định `3`).

```python
# Chạy macro combo chiêu với tốc độ gấp rưỡi
mumu_macro("combo_skill_arena", speed=1.5, wait=2)
```

---

## 6. Hệ Thống Vùng Tìm Kiếm (`region`)

H-Auto hỗ trợ 3 chế độ tìm kiếm hình ảnh:

1. **`region=auto` (Khuyên dùng)**:
   - Sử dụng vùng crop và vùng mở rộng (Search Padding) lưu trong file `.meta.json` tương ứng của ảnh (được tạo tự động khi dùng công cụ Cắt Ảnh trên giao diện Screenshot).
   - Tốc độ cực nhanh (**chỉ 1ms**), giảm tải CPU tối đa.
2. **`region=full`**:
   - Quét trên toàn bộ diện tích màn hình giả lập.
   - H-Auto tự động kích hoạt **Kim tự tháp 2 giai đoạn (Pyramid Search)**: thu nhỏ ảnh 2x để dò tìm vị trí sơ bộ, sau đó mới quét chi tiết cục bộ. Giúp quét full màn hình nhanh gấp 10 lần và triệt tiêu lỗi thiếu RAM.
3. **`region=(x1, y1, x2, y2)`**:
   - Giới hạn tìm kiếm trong khung chữ nhật chỉ định: góc trên bên trái `(x1, y1)` và góc dưới bên phải `(x2, y2)`.
   - Ví dụ: `click("icon_chat", region=(0, 0, 500, 300))`

---

## 7. Các Kịch Bản Mẫu Thực Tế Hoàn Chỉnh

### Kịch bản 1: Bỏ qua cốt truyện & Tự động vượt ải (Story Skip)
```python
status("Bắt đầu Skip cốt truyện")
loop:
    scan:
        click("btn_skip", region=auto, wait=1)
        click("btn_confirm_skip", region=auto, wait=1)
        click("btn_dialog_option_1", region=auto, wait=1)
        click("btn_auto_battle", region=auto, wait=2)
        click("btn_victory_ok", region=auto, wait=3)
    # Nếu màn hình đang chiếu cắt cảnh không có nút skip, chạm vào góc phải để gọi menu
    wait(1)
```

### Kịch bản 2: Vòng lặp cày ải 20 lần + Tự động mua thể lực + Thoát khi xong
```python
status("Bắt đầu chu kỳ cày 20 lượt")
loop(20):
    status("Vào trận")
    click("btn_start_battle", wait=3)

    # Chờ đánh xong trận, nếu lâu hơn 180s thì timeout
    until_click("btn_claim_reward", timeout=180, wait=2)
    click("btn_next_match", wait=3)

    scan:
        # Nếu hết thể lực hiện bảng mua
        if exists("popup_out_of_stamina"):
            status("Hết thể lực! Mua thêm bình năng lượng")
            click("btn_buy_stamina", wait=2)
            click("btn_confirm_buy", wait=2)

status("Đã hoàn thành xuất sắc 20 lượt cày!")
restart_app("com.game.rpg", wait=5)
```

### Kịch bản 3: Đấu trường Arena kết hợp MuMu Macro
```python
status("Bắt đầu leo rank Arena")
loop(5):
    click("btn_find_match", wait=3)
    until_click("icon_battle_start", timeout=30, wait=1)

    status("Đang chạy chuỗi combo macro...")
    mumu_macro("arena_combo_turn1", speed=1.2, wait=1)

    # Chờ bảng kết quả thắng/thua
    until_click("btn_arena_finish", timeout=60, wait=2)
    click("btn_arena_finish", wait=2)
status("Hoàn tất 5 trận Arena!")
```
