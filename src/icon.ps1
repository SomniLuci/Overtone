# The app icon: black on white. Six marks to choose from; build.ps1 names the one in use.
Add-Type -AssemblyName PresentationCore,WindowsBase
# each mark: list of (path, stroke width; 0 = filled), on a 64 x 64 square
$marks=[ordered]@{
 '1'=@(@('M17,17 V47',7),@('M27,22.5 V41.5',7),@('M37,27.5 V36.5',7),@('M47,31.9 V32.1',7))
 '2'=@(,@('M24,18.5 L46,32 L24,45.5 Z',-7)); '2w'=@(,@('M12,36 C21,36 22,26 29,26 C36,26 35,38 42,38 C46,38 48,32 53,32',4.5))
 '3'=@(@('M46.5,30 A16.5,16.5 0 1 0 42.6,41',6.5),@('M41,40 L48,48',6.5),@('M46.5,30 A16.5,16.5 0 0 1 42.6,41',6.5),@('M27,24.5 L38.5,31 L27,37.5 Z',-3))
 '4'=@(@('M17,18 H47',6),@('M17,46 H47',6),@('M17,18 V46',6),@('M28,26.5 L39,32 L28,37.5 Z',-3))
 '5'=@(@('M19,15 V49',5),@('M32,15 V49',5),@('M45,15 V49',5),@('M19,38.9 V39.1',14),@('M32,23.9 V24.1',14),@('M45,33.9 V34.1',14))
 '6'=@(@('M12,32 H27 A8,8 0 1 0 24.5,38',5.5),@('M52,24 V48',5.5),@('M52,32 A8,8 0 1 0 36,32 A8,8 0 1 0 52,32',5.5))
}
function Paint($dc,$k,$x,$y,$size){
 $z=$size/64; $dc.PushTransform((New-Object Windows.Media.TranslateTransform $x,$y)); $dc.PushTransform((New-Object Windows.Media.ScaleTransform $z,$z))
 $m=1.5; $dc.DrawRoundedRectangle([Windows.Media.Brushes]::White,$null,(New-Object Windows.Rect $m,$m,(64-2*$m),(64-2*$m)),15,15)
 $ink=New-Object Windows.Media.SolidColorBrush ([Windows.Media.Color]::FromRgb(12,12,14))
 foreach($set in $k,"${k}w"){ if($marks.Contains($set)){ $br=if($set -eq $k){$ink}else{[Windows.Media.Brushes]::White}; foreach($q in $marks[$set]){ $pen=New-Object Windows.Media.Pen $br,([math]::Abs($q[1])); $pen.StartLineCap=$pen.EndLineCap='Round'; $pen.LineJoin='Round'; $fill=$null; if($q[1] -le 0){$fill=$br}; $dc.DrawGeometry($fill,$pen,[Windows.Media.Geometry]::Parse($q[0])) } } }
 $dc.Pop(); $dc.Pop() }
# Writes an .ico with one of the marks, drawn separately for every size so the small ones stay sharp.
function Save-Icon($k,$file){
 $sizes=16,20,24,32,40,48,64,256; $all=@()
 foreach($s in $sizes){ $v=New-Object Windows.Media.DrawingVisual; $dc=$v.RenderOpen(); Paint $dc $k 0 0 $s; $dc.Close(); $b=New-Object Windows.Media.Imaging.RenderTargetBitmap $s,$s,96,96,([Windows.Media.PixelFormats]::Pbgra32); $b.Render($v)
  $e=New-Object Windows.Media.Imaging.PngBitmapEncoder; $e.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($b)); $ms=New-Object IO.MemoryStream; $e.Save($ms); $all+=,$ms.ToArray() }
 $o=New-Object IO.MemoryStream; $w=New-Object IO.BinaryWriter $o; $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count); $at=6+16*$sizes.Count
 for($i=0;$i -lt $sizes.Count;$i++){ $w.Write([byte]($sizes[$i]%256)); $w.Write([byte]($sizes[$i]%256)); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$all[$i].Length); $w.Write([uint32]$at); $at+=$all[$i].Length }
 foreach($p in $all){ $w.Write([byte[]]$p) }; [IO.File]::WriteAllBytes($file,$o.ToArray()) }