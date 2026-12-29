# AutoShutdown

> Ứng dụng nhỏ chạy dưới khay hệ thống Windows: **tự tắt máy khi không có ai sử dụng**, kèm **hẹn giờ tắt máy**. Gọn, không cần cài đặt, không cần quyền admin.

![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6)
![Language](https://img.shields.io/badge/C%23-.NET%20Framework%204.x-512BD4)
![UI](https://img.shields.io/badge/UI-WinForms%20(custom%20drawn)-3DDC97)
![Size](https://img.shields.io/badge/binary-single%20.exe-informational)

<p align="center">
  <img src="docs/screenshots/overview.png" width="300" alt="Màn hình Tổng quan">
  <img src="docs/screenshots/schedule.png" width="300" alt="Màn hình Hẹn giờ">
  <img src="docs/screenshots/energy.png" width="300" alt="Màn hình Điện năng">
</p>

---

## Mục lục

- [Tính năng](#tính-năng)
- [Cài đặt và chạy](#cài-đặt-và-chạy)
- [Cách dùng](#cách-dùng)
- [Cách hoạt động](#cách-hoạt-động)
- [Tính điện năng](#tính-điện-năng)
- [Cấu trúc mã nguồn](#cấu-trúc-mã-nguồn)
- [Build từ mã nguồn](#build-từ-mã-nguồn)
- [Cấu hình và dữ liệu](#cấu-hình-và-dữ-liệu)
- [Câu hỏi thường gặp](#câu-hỏi-thường-gặp)
- [Lộ trình](#lộ-trình)

---

## Tính năng

| Tính năng | Mô tả |
|---|---|
| **Tự tắt khi không dùng** | Đo thời gian không có thao tác chuột/bàn phím. Hết X phút thì tắt máy. |
| **Hẹn giờ tắt máy** | Tắt sau 15 phút đến 3 giờ chỉ với một cú bấm, hoặc tắt vào giờ cố định (một lần hay mỗi ngày). |
| **Cảnh báo đếm ngược** | Cửa sổ luôn nằm trên cùng, có âm báo. Động vào chuột/bàn phím hoặc bấm *Tôi vẫn đang dùng* là hủy. |
| **Không tắt nhầm** | Bỏ qua khi đang xem video hoặc tải file (có app giữ máy thức), khi các app ngoại lệ đang chạy, hoặc ngoài khung giờ đã chọn. |
| **Điện năng** | Công suất đang dùng (màn hình / card đồ họa / CPU / còn lại), thời gian bật máy, số kWh và tiền điện theo ngày, tuần, tháng. Ước tính điện tiết kiệm được nhờ tự tắt máy. |
| **Giữ máy chạy** | Máy không ngủ và không tự tắt. Luôn ngược với *Tự tắt máy*: bật cái này thì cái kia tắt. |
| **Ngủ sau / Ngủ đông sau** | Chọn sau bao lâu không dùng thì Windows cho máy ngủ (khi cắm điện) và ngủ đông, từ 1 phút đến 5 giờ hoặc *Không bao giờ*. Ghi thẳng vào *Sleep after* và *Hibernate after* của Windows. Chỉ có tác dụng khi *Tự tắt máy* và *Giữ máy chạy* đều tắt. |
| **Tạm dừng 1 giờ** | Tạm ngưng nhanh từ cửa sổ chính hoặc menu khay. |
| **Mở cùng Windows** | Tự chạy ẩn dưới khay khi đăng nhập. |
| **Nhật ký** | Ghi lại mọi lần tắt máy, hủy, bỏ qua và đổi cài đặt. |
| **Tự lưu** | Mọi thay đổi được lưu ngay, không có nút *Lưu*. |

<p align="center">
  <img src="docs/screenshots/warning.png" width="360" alt="Cửa sổ cảnh báo đếm ngược">
  <img src="docs/screenshots/tray.png" alt="Menu khay hệ thống">
</p>

## Cài đặt và chạy

**Yêu cầu:** Windows 10 hoặc 11. .NET Framework 4.x đã có sẵn trong Windows, không cần cài thêm gì.

1. Tải `AutoShutdown.exe` trong mục *Releases*, hoặc tự build (xem [Build từ mã nguồn](#build-từ-mã-nguồn)).
2. Đặt file ở một thư mục cố định, ví dụ `%LOCALAPPDATA%\AutoShutdown\`.
3. Chạy `AutoShutdown.exe`. Icon nút nguồn sẽ xuất hiện dưới khay hệ thống.
4. Vào **Cài đặt** và bật **Mở cùng Windows** để app tự chạy mỗi lần bật máy.

> App chỉ cho chạy **một bản** cùng lúc. Mở thêm lần nữa sẽ có thông báo app đang chạy.

**Gỡ bỏ:** tắt *Mở cùng Windows*, chuột phải vào icon và chọn **Thoát app**, rồi xóa file `.exe` và thư mục `%APPDATA%\AutoShutdown`.

## Cách dùng

| Thao tác | Kết quả |
|---|---|
| Bấm vào icon dưới khay | Mở cửa sổ chính |
| Chuột phải vào icon | Menu nhanh: mở app, tạm dừng 1 giờ, hẹn giờ, thoát |
| Bấm **X** trên cửa sổ | Chỉ ẩn xuống khay, app vẫn chạy |
| Trong cửa sổ cảnh báo | Động chuột/bàn phím, bấm **Tôi vẫn đang dùng**, `Enter` hoặc `Esc` đều hủy |

**Bốn màn hình chính:**

- **Tổng quan:** kéo nút trên viền vòng tròn để chỉnh thời gian tự tắt (một vòng là 1 giờ, mỗi nấc 5 phút, tối đa 10 giờ), công tắc *Tự tắt máy* và *Giữ máy chạy*, thời gian ngủ và ngủ đông, nút tạm dừng và tắt màn hình.
- **Hẹn giờ:** sáu nút đặt nhanh, hoặc chọn giờ cố định. Ô chọn giờ đổi bằng mũi tên hoặc lăn chuột, phút đổi theo bước 5 phút.
- **Điện năng:** công suất hiện tại, thời gian bật, điện tiêu thụ và tiền điện của hôm nay / tuần này / tháng này, cùng phần tiết kiệm nhờ tự tắt máy.
- **Cài đặt:** các trường hợp không tắt máy, khung giờ, thời gian báo trước, nút thử cảnh báo, mở cùng Windows và nhật ký.

| Tự tắt máy | Giữ máy chạy | Máy sẽ |
|---|---|---|
| Bật | Tắt | Thức đến giờ rồi tắt. Ngủ và ngủ đông bị khóa |
| Tắt | Bật | Không ngủ, không tự tắt. Ngủ và ngủ đông bị khóa |
| Tắt | Tắt | Không tự tắt, chỉ ngủ và ngủ đông theo giờ đã đặt |

> **Hẹn giờ khác chế độ không dùng máy:** khi đến giờ hẹn, động chuột **không** hủy được lệnh tắt, vì có thể bạn vẫn đang ngồi dùng máy. Muốn hủy thì phải bấm nút trên cửa sổ đếm ngược.

## Cách hoạt động

```
 ┌──────────── mỗi 1 giây ────────────┐
 │                                    ▼
 │   Đến giờ hẹn? ──có──► Cảnh báo (chỉ hủy bằng nút) ──► Thực hiện
 │        │không
 │        ▼
 │   Bật & không tạm dừng? ──không──► bỏ qua
 │        │có
 │        ▼
 │   Thời gian không dùng ≥ X phút? ──chưa──► cập nhật giao diện
 │        │rồi
 │        ▼
 │   Có lý do chặn? (khung giờ / app giữ máy thức / app ngoại lệ)
 │        │không                         │có ──► ghi log, chờ tiếp
 │        ▼
 └── Cảnh báo (động chuột là hủy) ──hết giờ──► Thực hiện ──► chờ người dùng quay lại
```

| Việc | Cách làm |
|---|---|
| Đo thời gian không dùng | `GetLastInputInfo` (user32), so với `GetTickCount` |
| Phát hiện xem video / tải file | `CallNtPowerInformation(SystemExecutionState)`: cờ `ES_DISPLAY_REQUIRED`, `ES_SYSTEM_REQUIRED`, `ES_AWAYMODE_REQUIRED`. Không cần quyền admin |
| Tắt máy | `shutdown.exe /s /t 0`, **không** dùng `/f` nên Windows vẫn hỏi lưu file chưa lưu |
| Giữ máy thức | `SetThreadExecutionState(ES_SYSTEM_REQUIRED)` khi bật *Tự tắt máy* hoặc *Giữ máy chạy*. App nhả ra trong lúc kiểm tra app khác có giữ máy thức không, để không nhầm chính mình |
| Máy vừa thức dậy | Bộ đếm của Windows tính cả lúc máy ngủ, nên app đếm lại từ đầu khi máy thức dậy |
| Ngủ sau | `PowerWriteACValueIndex` cho *Sleep after* (giống `powercfg /change standby-timeout-ac`, 0 = không bao giờ). Không đổi thời gian ngủ khi chạy pin |
| Ngủ đông sau | `PowerWriteACValueIndex` / `PowerWriteDCValueIndex` cho *Hibernate after* của gói nguồn đang dùng (giống `powercfg /change hibernate-timeout-ac`). Không cần quyền admin. 0 = không bao giờ |
| Mở cùng Windows | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, chạy với tham số `--tray` |
| Hẹn giờ bị lỡ | Nếu máy đang ngủ hoặc tắt lúc tới giờ hẹn và đã trễ hơn 5 phút thì bỏ qua lần đó, để mở máy lên không bị tắt ngay |

## Tính điện năng

Không có đồng hồ điện thật, nên app **ước tính** công suất mỗi giây rồi cộng dồn (sai lệch khoảng ±15–20%):

```
Công suất = (GPU + CPU + phần còn lại) × 1,15 + màn hình
  GPU        đo thật bằng nvidia-smi (power.draw), cập nhật mỗi 3 giây; không có NVIDIA thì bỏ qua
  CPU        8 W + tải CPU × (TDP − 8 W), tải lấy từ GetSystemTimes
  còn lại    30 W (mainboard, RAM, ổ đĩa, quạt)
  × 1,15     hao hụt của nguồn (PSU)
  màn hình   công suất bạn nhập khi màn hình bật, 0,5 W khi màn hình tắt
```

| Số liệu | Cách tính |
|---|---|
| Thời gian bật | Cộng dồn khi app chạy. Khoảng trống > 30 giây (máy ngủ) không tính. Lúc khởi động máy, phần thời gian trước khi app chạy (< 30 phút) tính theo công suất lúc nghỉ |
| Điện tiêu thụ | Tổng công suất × thời gian, lưu theo ngày vào `energy.csv` |
| Tiền điện | kWh × giá điện (mặc định 3.000 đ/kWh, đổi bằng nút *Sửa giá điện* trong tab Điện năng) |
| Tiết kiệm | Từ lúc app tắt máy đến lúc máy chạy lại, nhân với công suất nghỉ trung bình (mặc định 85 W). Tối đa 12 giờ mỗi lần |

Muốn số chính xác tuyệt đối thì cần ổ cắm đo điện (xem [Lộ trình](#lộ-trình)).

## Cấu trúc mã nguồn

```
AutoShutdown/
├── src/
│   ├── Program.cs       Điểm vào; chỉ cho chạy 1 bản (Mutex); đọc tham số --tray
│   ├── TrayApp.cs       Lõi: vòng kiểm tra mỗi giây, hẹn giờ, tắt máy, menu khay
│   ├── MainForm.cs      Cửa sổ chính: Tổng quan / Hẹn giờ / Điện năng / Cài đặt (+ các trang con, Nhật ký)
│   ├── EnergyMeter.cs   Ước tính công suất, cộng dồn kWh theo ngày, đọc GPU (nvidia-smi), theo dõi màn hình
│   ├── WarningForm.cs   Cửa sổ cảnh báo đếm ngược
│   ├── Widgets.cs       Control tự vẽ: RoundButton, ToggleSwitch, TimeDial, Segmented, Stepper, TimeSpinner, StackBar…
│   ├── Theme.cs         Bảng màu, font, hàm vẽ bo góc và icon nét
│   ├── Settings.cs      Đọc/ghi settings.ini, khởi động cùng Windows, Logger
│   └── Native.cs        P/Invoke: idle time, trạng thái nguồn, thanh tiêu đề tối
├── docs/screenshots/    Ảnh chụp giao diện
└── build.ps1            Script build bằng csc.exe có sẵn trong Windows
```

**Một vài quyết định thiết kế:**

- **.NET Framework 4.x + `csc.exe` có sẵn:** build và chạy trên mọi máy Windows 10/11 mà không cần cài SDK hay runtime. Kết quả là một file `.exe` duy nhất, rất nhẹ.
- **Giao diện tự vẽ trên WinForms:** giao diện tối, bo góc theo bản thiết kế, không dùng thư viện ngoài.
- **Cú pháp C# 5:** để tương thích với `csc.exe` của .NET Framework, nên không dùng `$"..."`, `?.` hay `=>`.

## Build từ mã nguồn

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

File kết quả: `bin\AutoShutdown.exe`. Nếu app đang chạy thì phải **thoát** trước, vì Windows không cho ghi đè file `.exe` đang chạy.

Muốn dùng Visual Studio hay .NET SDK thì có thể tạo project WinForms nhắm .NET Framework 4.x, thêm toàn bộ file trong `src/` và tham chiếu `System.Windows.Forms`, `System.Drawing`.

## Cấu hình và dữ liệu

| File | Nội dung |
|---|---|
| `%APPDATA%\AutoShutdown\settings.ini` | Cài đặt, dạng `key=value` |
| `%APPDATA%\AutoShutdown\log.txt` | Nhật ký hoạt động |
| `%APPDATA%\AutoShutdown\energy.csv` | Điện năng theo ngày: `date,on_seconds,idle_seconds,wh,saved_seconds,saved_wh` |
| `%APPDATA%\AutoShutdown\energy-state.ini` | Trạng thái để tính phần tiết kiệm giữa các lần bật máy |

```ini
Enabled=True              ; bật tự tắt khi không dùng
TimeoutMinutes=30         ; số phút không dùng
WarningSeconds=60         ; đếm ngược trước khi thực hiện
RespectPowerRequests=True ; không tắt khi có app giữ máy thức
ExcludedProcesses=obs64, steam
UseActiveHours=False      ; chỉ tự tắt trong khung giờ
ActiveFromHour=23
ActiveToHour=7
ScheduleDaily=False       ; hẹn giờ tắt máy mỗi ngày
ScheduleHour=23
ScheduleMinute=0
ElectricityPrice=3000     ; giá điện (đ/kWh)
MonitorWatts=25           ; công suất màn hình khi bật (W)
CpuMaxWatts=65            ; TDP của CPU (W)
```

## Câu hỏi thường gặp

**Máy không tự tắt dù đã quá thời gian?**
Mở màn Tổng quan. Nếu vòng tròn màu cam thì dòng bên dưới ghi lý do. Thường là có app đang giữ máy thức (trình duyệt có tab video, app tải file…). Bạn có thể tắt tùy chọn *Không tắt khi xem video, tải file* trong **Cài đặt**. Muốn biết app nào đang giữ máy thức thì chạy `powercfg /requests` trong cửa sổ PowerShell mở bằng quyền admin.

**Máy có ngủ trước khi app kịp tắt không?**
Không. Khi bật *Tự tắt máy*, app giữ máy thức đến giờ tắt. Nếu bạn tự cho máy ngủ thì app dừng theo, và đếm lại từ đầu khi máy thức dậy.

**Lệnh tắt máy chạy rồi nhưng máy vẫn bật?**
App không ép đóng các app khác. Nếu có file chưa lưu, Windows sẽ dừng lại hỏi bạn.

**App có gửi dữ liệu đi đâu không?**
Không. App không kết nối mạng, mọi dữ liệu nằm trong `%APPDATA%\AutoShutdown`.

## Lộ trình

- [x] Tab **Điện năng**: ước tính điện tiêu thụ, tiền điện và điện tiết kiệm được
- [ ] Đọc số điện thật từ ổ cắm thông minh (Tapo P110…)
- [ ] Hẹn giờ theo ngày trong tuần
- [ ] Bản cài đặt (installer) và tự cập nhật
