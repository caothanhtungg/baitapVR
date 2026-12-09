# NHÓM 4 — Khám phá Hệ Mặt Trời (ORBITAL VR)

Ứng dụng thực tế ảo giáo dục khám phá Hệ Mặt Trời hỗ trợ **Google Cardboard XR (Android)** và chạy kiểm thử trực tiếp trên **PC (Unity Editor)** bằng tay cầm Xbox hoặc bàn phím.

---

## Tải bản cài đặt Android (APK)

- **Release mới nhất:** [ORBITAL NHÓM 4 - 8K QA (`v1.0-nhom4-8k`)](https://github.com/caothanhtungg/baitapVR/releases/tag/v1.0-nhom4-8k)
- **Tệp APK:** `ORBITAL_NHOM4_8K_QA_2026-12-09.apk` (Android 8.0 / API 26 trở lên, kiến trúc `ARM64`, Package ID: `com.tung.duanVR`)

---

## Tính năng chính

1. **Màn hình chuẩn bị (`Assets/Scenes/ManHinhChuanBi.unity`)**
   - Thiết lập cấu hình kính Google Cardboard (dùng cấu hình đã lưu, kính phổ thông hoặc quét mã QR).
   - Kiểm tra thiết bị đầu vào, hướng dẫn sử dụng nhanh và xem đầy đủ giấy phép bên thứ ba.
2. **Khám phá Hệ Mặt Trời 3D (`Assets/Scenes/KhongGianVR.unity`)**
   - Quan sát Mặt Trời, 8 hành tinh và Mặt Trăng quay quanh Trái Đất theo quỹ đạo elip.
   - Di chuyển tự do 360° quanh Hệ Mặt Trời, bảng thông tin tự động neo theo tầm nhìn khi đổi vị trí.
   - Chọn Trái Đất để chuyển trực tiếp giữa **Ban ngày (Daymap)** và **Ban đêm (Nightmap)**.
3. **Hành trình Vũ trụ (`Space Journey`)**
   - Tham quan lần lượt 8 hành tinh với 24 góc nhìn trực quan; riêng Trái Đất hiển thị Mặt Trăng bay theo quỹ đạo elip cùng mô hình trạm ISS và nút chuyển **Daymap / Nightmap** đồng bộ.
4. **Kiến tạo Hệ Mặt Trời Lite (`Solar System Creator Lite`)**
   - Tinh chỉnh thông số quỹ đạo, tốc độ quay và đặt lại toàn bộ về trạng thái mặc định.

---

## Điều khiển nhanh

| Thiết bị | Hành động | Điều khiển |
| :--- | :--- | :--- |
| **Kính Cardboard (Android)** | Nhìn & chọn mục | Nhìn vào mục tiêu và giữ **1,5 giây** (Gaze Dwell), hoặc bấm nút **A** trên tay cầm |
| **Tay cầm Xbox / Bluetooth** | Di chuyển / Xoay nhìn (PC) | **Left Stick** đi bộ • **Right Stick** xoay góc nhìn (PC) |
| **Tay cầm Xbox / Bluetooth** | Thao tác chung | **A** chọn • **B** quay lại • **Y** căn giữa góc nhìn • **Start** mở Menu VR |
| **Bàn phím & Chuột (PC Editor)** | Di chuyển & Xoay nhìn | **WASD / Mũi tên** đi bộ • **I / J / K / L** hoặc **giữ Chuột phải** xoay đầu (**C** khóa chuột) |
| **Bàn phím & Chuột (PC Editor)** | Thao tác chung | **E / Enter / Space** chọn • **Esc** quay lại • **R** căn góc nhìn • **P** mở Menu VR |

---

## Mở mã nguồn trong Unity

- **Phiên bản Unity:** `6000.3.27f2` (Unity 6.3 LTS)
- **Công nghệ chính:** Universal Render Pipeline (`17.3.0`), Unity Input System (`1.20.1`), XR Interaction Toolkit (`3.5.1`), Google Cardboard XR Plugin (`com.google.xr.cardboard`).
- **Cách chạy:** Clone repo, mở dự án bằng Unity `6000.3.27f2`, mở scene `Assets/Scenes/ManHinhChuanBi.unity` và nhấn **Play** để trải nghiệm trên PC hoặc build **Android ARM64 (IL2CPP)**.

---

## Nguồn tư liệu & Giấy phép bên thứ ba

Toàn bộ văn bản giấy phép được đóng gói sẵn trong `Assets/StreamingAssets/ThirdPartyLicenses/` và hiển thị tại mục **Nguồn tư liệu & Ghi công** trong ứng dụng:
- **Solar System Scope:** Texture các hành tinh, Mặt Trời, Mặt Trăng, bầu trời sao (`CC BY 4.0`).
- **Poly by Google:** Mô hình International Space Station (`CC BY 3.0`).
- **NASA 3D Resources / NASA Media:** Tài nguyên tham khảo tàu thăm dò và bề mặt vệ tinh (không hàm ý sự bảo trợ của NASA).
- **The Inter Project Authors & Liberation Sans:** Bộ phông chữ (`SIL Open Font License 1.1`).
- **Kenney & Quaternius (Ultimate Space Kit, March 2023):** Âm thanh UI và mô hình phụ trợ (`CC0 1.0 Universal`).
