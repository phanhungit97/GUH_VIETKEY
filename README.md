# GUH_VIETKEY

Bộ gõ Tiếng Việt cho Windows (.NET 9) với giao diện Cyber-HUD hiện đại và tính năng **tự động tắt bộ gõ theo game/ứng dụng** (App Exclusion) — giúp bạn chơi game không bị dính phím `W/A/S/D`, nhưng khi `Alt + Tab` ra trình duyệt hoặc ứng dụng khác vẫn gõ Tiếng Việt bình thường.

---

## Tính năng nổi bật

- **Bộ gõ Tiếng Việt Unicode (`Telex` & `VNI`):**
  - Hỗ trợ đầy đủ dấu thanh, chữ `đ/Đ`, `ă, â, ê, ô, ơ, ư`, quy tắc `gi`/`qu`, `ươ`, giữ nguyên chữ hoa/thường.
  - Hỗ trợ nhấn đúp phím dấu để hoàn tác (`aaa → aa`, `ass → as`, `ww → w`).
  - Tùy chọn **Đặt dấu kiểu mới** (`oà, uý`) hoặc kiểu cũ (`òa, úy`).
  - Xử lý lỗi gõ chữ đầu tiên trên thanh địa chỉ trình duyệt (Chrome, Edge, Brave, Cốc Cốc...).
- **Tự động tắt theo Game / Ứng dụng (App Exclusion):**
  - Tự động nhận diện cửa sổ đang active (hỗ trợ cả game chạy qua launcher và game Microsoft Store/UWP).
  - Khi vào game/app trong danh sách loại trừ: tự động tạm dừng bộ gõ (icon khay chuyển sang màu vàng cam `E`).
  - Khi chuyển ra trình duyệt / app khác: tự động bật lại Tiếng Việt (`V` màu đỏ).
  - Thêm app loại trừ nhanh qua 4 cách: **+ Chặn nhanh** app vừa mở, **+ Chọn app đang chạy**, **+ Chọn file .exe**, hoặc **nhập tên tiến trình** (vd: `valorant.exe`, `leagueclientux.exe`).
- **Phím tắt & Âm thanh:**
  - Phím tắt chuyển nhanh Anh/Việt: `Ctrl + Shift` (mặc định) hoặc `Alt + Z`.
  - Phát âm thanh chuông nhẹ mỗi khi chuyển chế độ (có thể bật/tắt).
- **Nhẹ & Tối ưu RAM:**
  - Chỉ 1 file duy nhất [`GUH_VIETKEY.exe`](GUH_VIETKEY.exe) (~1.3 MB).
  - Tự giải phóng cửa sổ UI và tối ưu RAM khi ẩn xuống khay hệ thống.
  - Tùy chọn **Khởi động cùng Windows** và **Thu nhỏ xuống khay khi mở**.

---

## Tải về & Sử dụng

1. Tải trực tiếp file [`GUH_VIETKEY.exe`](GUH_VIETKEY.exe) (hoặc tải tại mục [Releases](https://github.com/phanhungit97/GUH_VIETKEY/releases/tag/v1.0.0)).
2. Chạy `GUH_VIETKEY.exe` trên **Windows 10 / Windows 11 (64-bit)**.
   - *Yêu cầu:* Máy cần cài sẵn [.NET 9 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/9.0) (nếu chưa có, Windows sẽ tự hiện hộp thoại tải 1-click khi mở file).
   - *Lưu ý khi chơi game:* Một số game chạy bằng quyền **Administrator** — nếu muốn nhận diện phím ổn định khi cửa sổ game đang active, hãy chạy `GUH_VIETKEY.exe` với quyền **Run as administrator**.
