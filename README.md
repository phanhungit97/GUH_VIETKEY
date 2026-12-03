# GUH_VIETKEY

Bộ gõ Tiếng Việt cho Windows (.NET 9 WPF) với giao diện Cyber-HUD hiện đại và tính năng **tự động tắt bộ gõ theo game/ứng dụng** (App Exclusion) — giúp bạn chơi game không bị dính phím `W/A/S/D`, nhưng khi `Alt + Tab` ra trình duyệt hoặc ứng dụng khác vẫn gõ Tiếng Việt bình thường.

---

## Tính năng nổi bật

- **Bộ gõ Tiếng Việt Unicode (`Telex` & `VNI`):**
  - Hỗ trợ đầy đủ dấu thanh, chữ `đ/Đ`, `ă, â, ê, ô, ơ, ư`, quy tắc `gi`/`qu`, `ươ`, giữ nguyên chữ hoa/thường.
  - Hỗ trợ nhấn đúp phím dấu để hoàn tác (`aaa → aa`, `ass → as`, `ww → w`).
  - Tùy chọn **Đặt dấu kiểu mới** (`oà, uý`) hoặc kiểu cũ (`òa, úy`).
  - Xử lý lỗi gõ chữ đầu tiên trên thanh địa chỉ trình duyệt (Chrome, Edge, Brave, Cốc Cốc...).
- **Tự động tắt theo Game / Ứng dụng (App Exclusion):**
  - Tự động nhận diện cửa sổ đang active (`GetForegroundWindow` + `EnumWindows` + giải mã tiến trình UWP bên trong `ApplicationFrameHost.exe`).
  - Khi vào game/app trong danh sách loại trừ: tự động tạm dừng bộ gõ (icon khay chuyển sang màu vàng cam `E`).
  - Khi chuyển ra trình duyệt / app khác: tự động bật lại Tiếng Việt (`V` màu đỏ).
  - Thêm app loại trừ nhanh qua 4 cách: **+ Chặn nhanh** app vừa mở, **+ Chọn app đang chạy**, **+ Chọn file .exe**, hoặc **nhập tên tiến trình** (vd: `valorant.exe`, `leagueclientux.exe`).
- **Phím tắt & Âm thanh:**
  - Phím tắt chuyển nhanh Anh/Việt: `Ctrl + Shift` (mặc định) hoặc `Alt + Z`.
  - Phát âm thanh chuông nhẹ mỗi khi chuyển chế độ (có thể bật/tắt).
- **Nhẹ & Tối ưu RAM:**
  - File chạy đơn lẻ (`publish/GUH_VIETKEY.exe` ~1.3 MB).
  - Tự giải phóng cửa sổ UI và trim Working Set khi ẩn xuống khay hệ thống.
  - Tùy chọn **Khởi động cùng Windows** và **Thu nhỏ xuống khay khi mở**.

---

## Tải về & Sử dụng

1. Tải trực tiếp file thực thi tại: [`publish/GUH_VIETKEY.exe`](publish/GUH_VIETKEY.exe)
2. Chạy `GUH_VIETKEY.exe` trên **Windows 10 / Windows 11 (64-bit)**.
   - *Yêu cầu:* Máy cần cài sẵn [.NET 9 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/9.0) (nếu chưa có, Windows sẽ tự hiện hộp thoại tải 1-click khi mở file).
   - *Lưu ý khi chơi game:* Một số game chạy bằng quyền **Administrator** — nếu muốn nhận diện phím ổn định khi cửa sổ game đang active, hãy chạy `GUH_VIETKEY.exe` với quyền **Run as administrator**.

---

## Cấu trúc mã nguồn

```text
├── UniKeySmart/                 # Mã nguồn ứng dụng WPF (.NET 9)
│   ├── Assets/                  # Icon (.ico) & tài nguyên giao diện Cyber-HUD
│   ├── Engine/                  # Bộ xử lý Telex & VNI (VietnameseEngine.cs)
│   ├── Models/                  # Cấu hình ứng dụng (AppSettings.cs)
│   └── Services/                # Keyboard hook, process watcher, tray icon, sound, memory
├── UniKeySmart.Tests/           # Unit test xUnit cho bộ gõ và chuẩn hóa tiến trình
├── images/                      # Bộ ảnh gốc Cyber-HUD
└── publish/GUH_VIETKEY.exe      # File thực thi đóng gói sẵn
```

---

## Tự build & chạy test từ mã nguồn

Yêu cầu **.NET 9 SDK**:

```powershell
# Chạy unit test
dotnet test UniKeySmart.sln

# Build bản Release
dotnet build UniKeySmart\UniKeySmart.csproj -c Release

# Đóng gói single-file .exe
dotnet publish UniKeySmart\UniKeySmart.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```
