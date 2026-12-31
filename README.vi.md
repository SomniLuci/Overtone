# Overtone

App chỉnh EQ trực quan kiêm nghe nhạc trong máy cho Windows 10/11 (64-bit). Overtone điều khiển [Equalizer APO](https://sourceforge.net/projects/equalizerapo/), nên EQ có tác dụng lên mọi âm thanh của máy.

*English: [README.md](README.md)*

![Overtone](docs/overtone-vi.png)

## Cài đặt

1. Cài Equalizer APO, tick vào tai nghe hoặc loa đang dùng, rồi khởi động lại máy.
2. Tải `Overtone.exe` ở mục [Releases](../../releases), để vào một thư mục riêng, ví dụ `D:\Overtone`. App lưu preset và cài đặt trong thư mục `Data` ngay bên cạnh.
3. Mở `Overtone.exe` rồi bấm **Dùng Overtone**.

**Xài Moondrop Para:** tải `Overtone-Para.zip`. Trong đó có app và EQ làm sẵn cho cả hai loại đệm.

Windows có thể báo "Windows protected your PC" vì app không có chữ ký số. Không yên tâm thì tự dựng từ mã nguồn, xem bên dưới.

Giao diện có tiếng Việt và tiếng Anh, lần mở đầu tiên theo ngôn ngữ của Windows.

## Có gì

**EQ**
- Nhấp đúp lên đồ thị để thêm chấm, kéo để chỉnh. Có thanh Bass / Vocal / Treble chỉnh nhanh.
- Chống clip và giữ âm lượng khi đổi EQ.
- So A/B hai EQ đã cân to bằng nhau, có chế độ bịt mắt.
- Khớp target: nghe thử liền, bấm lại là về EQ gốc.
- Dò treble, EQ theo bài, nghe riêng từng vùng tần số.
- Nhập EQ từ Peace (`.peace`) và file chữ của Equalizer APO, REW, AutoEq.

**Nghe nhạc**
- FLAC, MP3, M4A, WAV, AIFF, DSF, DFF và file `.cue`, nối bài không hở.
- Exclusive đưa nhạc ra DAC đúng sample rate của bài, EQ vẫn chạy.
- Playlist, yêu thích, hàng chờ, hẹn giờ tắt, nhập playlist m3u và foobar2000.
- Gộp các bản trùng thành một dòng và phát bản tốt nhất. File nhạc chỉ được đọc. App chỉ xóa khi bạn bấm xóa, và file vào Thùng rác.

**Giao diện**
- Màu nền và khung kính (tùy chọn) chuyển động theo ảnh bìa bài đang phát.
- Năm kiểu phổ nhạc, chế độ ngắm bìa toàn màn hình có lời chạy theo nhạc.

## Quyền riêng tư

App không thu thập gì. Hai tính năng có gửi tên bài và ca sĩ ra ngoài, cả hai **mặc định tắt**:
- **Bìa nét**: hỏi Apple, YouTube và YouTube Music để tìm ảnh bìa lớn.
- **Lời bài hát**: hỏi [LRCLIB](https://lrclib.net) để tìm lời.

**Phổ nhạc** cũng mặc định tắt. Khi nhạc phát từ app khác, nó nghe lại tiếng đang phát ra loa để vẽ. Nó không mở micro và không lưu gì, nhưng phần mềm diệt virus có thể hỏi quyền.

## Tự dựng

Không cần Visual Studio, vì trình biên dịch C# có sẵn trong Windows:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

File `Overtone.exe` hiện ra cạnh `build.ps1`.

## Số đo và target

Vùng chuẩn và các target chỉ tính cho **Moondrop Cosmo và Para**. Tai nghe khác thì số đó không đúng, nên bỏ tick "Hiện vùng chuẩn".

Vùng chuẩn và đáp tuyến Cosmo đọc từ đồ thị công khai của [Headphones.com](https://graph.headphones.com). Số đo Para, các loại đệm và target lấy từ số đo công khai của Super* Review, VSG, boizoff, Unheard Lab và cộng đồng. Số đo thuộc về người đo. Giấy phép MIT chỉ áp dụng cho mã nguồn của Overtone.

## Giấy phép

[MIT](LICENSE). Overtone không liên kết với Equalizer APO, Peace hay các hãng tai nghe được nhắc tên.
