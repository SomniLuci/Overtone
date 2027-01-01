# Overtone

App chỉnh EQ trực quan kiêm nghe nhạc trong máy cho Windows 10/11 (64-bit). Overtone điều khiển [Equalizer APO](https://sourceforge.net/projects/equalizerapo/), nên EQ có tác dụng lên mọi âm thanh của máy.

*English: [README.md](README.md)*

![Overtone](docs/overtone-vi.png)

## Cài đặt

1. Cài Equalizer APO, tick vào tai nghe hoặc loa đang dùng, rồi khởi động lại máy.
2. Tải `Overtone.exe` ở mục [Releases](../../releases), để vào một thư mục riêng, ví dụ `D:\Overtone`. App lưu preset và cài đặt trong thư mục `Data` ngay bên cạnh.
3. Mở `Overtone.exe` rồi bấm **Dùng Overtone**.

Muốn có EQ cho tai của bạn thì mở kho tai nghe, tìm tai, chọn target rồi bấm **Hiệu chỉnh**. Moondrop Para có sẵn trong đó với cả hai loại đệm (da đục lỗ và hybrid).

Windows có thể báo "Windows protected your PC" vì app không có chữ ký số. Không yên tâm thì tự dựng từ mã nguồn, xem bên dưới.

Giao diện có tiếng Việt và tiếng Anh, lần mở đầu tiên theo ngôn ngữ của Windows.

## Có gì

**EQ**
- Nhấp đúp lên đồ thị để thêm chấm, kéo để chỉnh. Có thanh Bass / Vocal / Treble chỉnh nhanh.
- Chống clip và giữ âm lượng khi đổi EQ.
- So A/B hai EQ đã cân to bằng nhau, có chế độ bịt mắt.
- Khớp target: nghe ngay, bấm lại để khôi phục EQ gốc.
- Kho hơn 3.900 tai nghe và IEM: chọn tai, chọn target, bấm một cái là có EQ riêng cho tai đó. Nhập được file số đo của bạn.
- Dò treble, EQ theo bài, nghe riêng từng vùng tần số.
- Nhấp đúp preset đang sửa để về bản đã lưu.
- Nhập EQ từ Peace (`.peace`) và file chữ của Equalizer APO, REW, AutoEq.

**Nghe nhạc**
- FLAC, MP3, M4A, WAV, AIFF, DSF, DFF và file `.cue`, nối bài không hở.
- Chọn một thư mục nhạc hoặc cả ổ đĩa. Thư mục của Windows và phần mềm được bỏ qua. Khi chọn cả ổ, âm thanh ngắn không có tên ca sĩ hay album cũng được bỏ qua.
- Exclusive đưa nhạc ra DAC đúng sample rate của bài, EQ vẫn chạy.
- Playlist, yêu thích, hàng chờ, hẹn giờ tắt, nhập playlist m3u và foobar2000.
- Trộn bài theo tâm trạng (vui, buồn, sôi động, chill) hoặc theo thể loại. App tự nghe thử nhạc trong máy để xếp, không gửi đi đâu.
- Gộp các bản trùng thành một dòng và phát bản tốt nhất. File nhạc chỉ được đọc. App chỉ xóa khi bạn bấm xóa, và file vào Thùng rác.

**Giao diện**
- Nền tối và nền sáng, đổi bằng một nút: giao diện mới mở ra thành vòng tròn từ nút đó. Menu và bảng nhỏ là kính mờ.
- Màu nền (tùy chọn) lấy từ ảnh bìa bài đang phát và chuyển động theo nhạc.
- Không có thanh tiêu đề: nền phủ tới mép trên cửa sổ. Kéo cửa sổ và chia màn hình của Windows vẫn như thường.
- Viền màu quanh đồ thị lấy theo ảnh bìa (tùy chọn).
- Bấm vào bìa nhỏ để phóng to ngay cạnh thư viện.
- Thanh chỉnh vùng chuẩn hiện mờ hay rõ. Chữ trên đồ thị tự đổi sáng hoặc tối theo ảnh phía sau.
- Bản đồ thu nhỏ của cửa sổ để ẩn hiện từng phần: bấm vào phần cần đổi. Màu lấy theo ảnh bìa.
- Nút hông chuột để lùi và tiến, như trong File Explorer.
- Toàn màn hình bằng Alt+Enter hoặc F11.
- Năm kiểu phổ nhạc, chế độ ngắm bìa toàn màn hình có lời chạy theo nhạc. Lời tiếng Nhật, Hàn, Trung có thể hiện thêm dòng tiếng Anh bên dưới (máy dịch).
- Đồng hồ VU hai kim (tùy chọn), đặt dưới bìa khi ngắm bìa hoặc thay cho thanh mức phát ra. Có mặt tối và mặt cổ điển, chỉnh được mức 0 VU. Với nhạc từ app khác, kim chỉ là ước lượng vì Windows chỉ cho biết mức đỉnh.
- Tiết kiệm điện: giới hạn chuyển động ở khoảng 60 hình mỗi giây và vẽ ít hơn. Tự bật trên máy có pin.

## Quyền riêng tư

App không thu thập gì. Các tính năng sau có gửi dữ liệu ra ngoài, tất cả **mặc định tắt**:
- **Bìa nét**: gửi tên bài, ca sĩ và album của bài đang phát cho Apple, YouTube và YouTube Music để tìm ảnh bìa lớn.
- **Lời bài hát**: gửi các thông tin đó cho [LRCLIB](https://lrclib.net) để tìm lời.
- **Dịch** trong chế độ ngắm bìa: gửi lời tiếng Nhật, Hàn, Trung cho Google Translate.

**Lấy bìa và tag trên mạng** gửi tên bài, ca sĩ và album của các bài bạn chọn cho Apple và Deezer, chỉ khi bạn bấm. **Kho tai nghe** tải số đo từ GitHub khi bạn bấm Hiệu chỉnh.

**Phổ nhạc** cũng mặc định tắt. Khi nhạc phát từ app khác, nó nghe lại tiếng đang phát ra loa để vẽ. Nó không mở micro và không lưu gì, nhưng phần mềm diệt virus có thể hỏi quyền.

## Tự dựng

Không cần Visual Studio, vì trình biên dịch C# có sẵn trong Windows:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

File `Overtone.exe` hiện ra cạnh `build.ps1`.

## Số đo và target

**Moondrop Cosmo và Para** có sẵn số đo và vùng chuẩn trong app. Tai khác thì chọn từ kho tai nghe: app chỉ chứa danh sách tên, còn số đo được tải từ kho công khai [AutoEq](https://github.com/jaakkopasanen/AutoEq) (giấy phép MIT) lúc bạn bấm Hiệu chỉnh, và luôn ghi tên người đo. Các đường target cho kho này cũng lấy từ AutoEq. Vùng chuẩn chỉ hiện với tai đo trên B&K 5128.

Vùng chuẩn và đáp tuyến Cosmo đọc từ đồ thị công khai của [Headphones.com](https://graph.headphones.com). Số đo Para, các loại đệm và target lấy từ số đo công khai của Super* Review, VSG, boizoff, Unheard Lab và cộng đồng. Số đo thuộc về người đo. Giấy phép MIT chỉ áp dụng cho mã nguồn của Overtone.

## Giấy phép

[MIT](LICENSE). Overtone không liên kết với Equalizer APO, Peace hay các hãng tai nghe được nhắc tên.
