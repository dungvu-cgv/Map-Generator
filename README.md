# Ball Map Generator

Ball Map Generator là một Unity project dùng để chuyển model 3D thành dữ liệu JSON gồm nhiều điểm quả bóng. Mỗi quả bóng có vị trí cục bộ `x`, `y`, `z` và màu `hexColor`, giúp tái dựng lại hình dạng hoặc bề mặt model bằng các quả bóng trong scene/game/tool khác.

Project hiện tập trung vào hai phần chính:

- Editor tools để sinh file map JSON từ mesh/model trong Unity.
- Runtime spawner để đọc JSON và spawn prefab quả bóng trong scene.

## Môi Trường

- Unity: `2022.3.62f2`
- Render pipeline: Universal Render Pipeline `14.0.12`
- Thư mục output mặc định: `Assets/GeneratedMaps`
- Scene mẫu: `Assets/Scenes/SampleScene.unity`

## Cấu Trúc Chính

- `Assets/Editor/BallMapGeneratorWindow.cs`: tool sinh JSON cơ bản từ một `MeshFilter`.
- `Assets/Editor/BallMapSquareCompareWindow.cs`: tool thử nghiệm/sosánh, kết hợp lưới tam giác đều và lưới vuông khi lấy mẫu bề mặt.
- `Assets/Editor/BallMapMaterialColorGeneratorWindow.cs`: tool sinh JSON từ một `GameObject`, đọc màu theo material/submesh.
- `Assets/Scripts/BallMapJsonSpawner.cs`: component runtime đọc JSON và spawn các quả bóng.
- `Assets/Scripts/BallMapColorPalette.cs`: bảng màu chuẩn và hàm parse màu hex.
- `Assets/GeneratedMaps`: các file JSON đã sinh sẵn để test.
- `Assets/Model/map`: model mẫu như bottle, egg, tree và material liên quan.
- `Assets/test prefab/Sphere.prefab`: prefab quả bóng mẫu.

## Format JSON

Các tool xuất ra file JSON có dạng:

```json
{
  "mapName": "sample-map",
  "balls": [
    {
      "x": -0.72,
      "y": 0.0,
      "z": -0.36,
      "hexColor": "#F23B47"
    }
  ]
}
```

Ý nghĩa:

- `mapName`: tên map, thường cũng là tên file.
- `balls`: danh sách các quả bóng.
- `x`, `y`, `z`: vị trí local của quả bóng trong không gian map/model.
- `hexColor`: màu quả bóng, được chọn từ bảng màu trong `BallMapColorPalette`.

## Các Tool Trong Unity

### Ball Map Generator

Menu: `Tools > Ball Map Generator`

Tool này nhận một `MeshFilter` và sinh các điểm bóng trên bề mặt mesh bằng lưới tam giác đều. Đây là tool chính nên dùng trước nếu model chỉ cần lấy vị trí theo bề mặt và không cần đọc màu material.

Tham số quan trọng:

- `3D Model`: `MeshFilter` chứa mesh đầu vào.
- `Map Name`: tên file JSON đầu ra.
- `Layer Count`: số lớp bóng được đẩy vào trong từ bề mặt model.
- `Model Scale`: hệ số phóng to/thu nhỏ model trước khi bắt đầu generate map. Tham số này dùng để cân model lớn/nhỏ khác nhau và không thay đổi kích thước quả bóng.
- `Ball Diameter`: đường kính bóng, đồng thời dùng làm khoảng cách cơ bản giữa các bóng.
- `Layer Spacing`: khoảng cách giữa các layer.
- `Sample Count`: số điểm mẫu tối đa được xét.
- `Unlimited Balls`: nếu bật, dùng `Desired Ball Count` để đặt số bóng mong muốn.
- `Max Balls`: số bóng tối đa khi không bật unlimited.
- `Output Folder`: thư mục lưu JSON.

### Ball Map Generator Square Compare

Menu: `Tools > Ball Map Generator Square Compare`

Tool này dùng để so sánh kết quả lấy mẫu khi kết hợp hai kiểu grid:

- Lưới tam giác đều.
- Lưới vuông.

Nó phù hợp khi bạn muốn thử mật độ hoặc phân bố bóng khác với generator chính. Kết quả vẫn xuất cùng schema JSON.

Tool này cũng có `Model Scale` giống generator chính để scale model trước khi sinh điểm bóng.

### Ball Map Generator Material Color

Menu: `Tools > Ball Map Generator Material Color`

Tool này nhận một `GameObject` gốc, tìm các `MeshFilter` và `Renderer` trên object hoặc con của nó, sau đó lấy màu từ material theo submesh. Nên dùng tool này khi màu bóng cần phản ánh màu material của model.

Tool đọc màu theo thứ tự:

- `_BaseColor`, thường dùng trong URP/Lit.
- `_Color`, thường dùng trong shader built-in hoặc shader đơn giản.
- Trắng nếu material không có thuộc tính màu phù hợp.

Tool này cũng có `Model Scale`. Với object có nhiều mesh con, scale được áp dụng trong local-space của `GameObject` gốc sau khi đã quy đổi vị trí các mesh con về cùng hệ tọa độ, rồi mới bắt đầu sampling.

## Luồng Sử Dụng Đề Xuất

1. Mở project bằng Unity `2022.3.62f2`.
2. Import hoặc kéo model 3D vào scene.
3. Chọn tool phù hợp trong menu `Tools`.
4. Gán `MeshFilter` hoặc `GameObject` đầu vào.
5. Điều chỉnh `Model Scale`, `Ball Diameter`, `Layer Count`, `Layer Spacing` và số bóng mong muốn.
6. Nhấn nút generate để tạo JSON.
7. Kiểm tra file trong `Assets/GeneratedMaps`.
8. Dùng `BallMapJsonSpawner` để spawn lại map bằng prefab bóng.

## Spawn JSON Trong Scene

Để dựng lại map từ JSON:

1. Tạo một empty `GameObject` trong scene.
2. Gắn component `BallMapJsonSpawner`.
3. Gán `jsonFile` bằng file JSON trong `Assets/GeneratedMaps`.
4. Gán `ballPrefab`, ví dụ `Assets/test prefab/Sphere.prefab`.
5. Tuỳ chỉnh:
   - `ballScale`: kích thước quả bóng khi spawn.
   - `spawnOffset`: offset toàn bộ map.
   - `clearExistingBalls`: xoá bóng cũ trước khi spawn lại.
   - `spawnOnStart`: tự spawn khi chạy scene.
6. Chạy scene hoặc gọi `SpawnFromJson()` từ script khác.

## Cách Tool Sinh Điểm Bóng

Các generator hoạt động theo ý tưởng:

- Duyệt qua tam giác của mesh.
- Áp dụng `Model Scale` lên model trước khi tạo grid/sampling nếu cần cân lại kích cỡ tổng thể của output.
- Tạo các điểm ứng viên trên bề mặt bằng grid.
- Gộp các điểm quá gần nhau để tránh trùng tại cạnh tam giác.
- Sắp xếp điểm theo khoảng cách tới vùng trung tâm.
- Tạo thêm nhiều layer bằng cách đẩy điểm vào trong theo hướng về tâm bounds.
- Kiểm tra khoảng cách tối thiểu giữa các bóng để hạn chế chồng lấn.
- Gán màu gần nhất từ palette trước khi xuất JSON.

Nếu mesh có vertex color, generator chính sẽ dùng màu đó. Nếu không có, tool sẽ tạo màu xấp xỉ theo vị trí rồi map về palette gần nhất. Với material generator, màu được đọc trực tiếp từ material/submesh.

## Bảng Màu

Bảng màu nằm trong:

```text
Assets/Scripts/BallMapColorPalette.cs
```

Bạn có thể thêm, xoá hoặc thay đổi các mã hex trong `Palette`. Khi xuất JSON, màu thực tế của điểm sẽ được quy về màu gần nhất trong bảng này để giữ output nhất quán.

## Ghi Chú Khi Làm Việc Với Model

- Model nên có mesh hợp lệ và không quá nhiều tam giác nếu muốn generate nhanh.
- Với object nhiều phần, nên dùng `Ball Map Generator Material Color`.
- Dùng `Model Scale` khi model import quá lớn hoặc quá nhỏ so với kích thước bóng mong muốn. Dùng `ballScale` trong `BallMapJsonSpawner` khi muốn đổi kích thước prefab quả bóng khi spawn.
- Nếu output quá ít bóng, tăng `Sample Count`, giảm `Ball Diameter`, hoặc tăng `Desired Ball Count`.
- Nếu bóng bị quá dày hoặc chồng nhau, tăng `Ball Diameter` hoặc giảm số bóng mong muốn.
- Tên map sẽ được sanitize trước khi ghi file để tránh ký tự không hợp lệ trong tên file.
- File JSON lớn là bình thường nếu `Desired Ball Count` cao.

## Hạn Chế Hiện Tại

- Tool chưa có preview trực tiếp trước khi ghi JSON.
- Chưa có automated test cho thuật toán sinh điểm.
- Màu từ texture chưa được sample trực tiếp; material generator chỉ đọc màu material.
- Runtime spawner tạo material instance cho từng bóng, phù hợp để test nhưng có thể cần tối ưu nếu spawn số lượng rất lớn.

## Hướng Phát Triển Có Thể Thêm

- Preview map trong EditorWindow trước khi xuất.
- Nút regenerate/spawn thử ngay trong scene.
- Sampling màu từ texture UV.
- Tối ưu runtime bằng object pooling hoặc GPU instancing.
- Thêm validator cho JSON và thống kê số bóng/màu/kích thước bounds.
