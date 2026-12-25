# Hệ thống đặt món và xử lý tại bếp

## Luồng xử lý

```mermaid
flowchart LR
    Client[OrderClient / Web] -->|POST REST JSON| API[OrderApi]
    API -->|Order + Outbox transaction| DB[(SQLite)]
    API -->|202 Accepted| Client
    API -->|Persistent orders.created| MQ[(RabbitMQ)]
    MQ --> Kitchen[KitchenWorker]
    Kitchen -->|gRPC estimate| Grpc[Kitchen.GrpcService]
    Kitchen -->|Status + ETA + outbox| DB
    Kitchen -->|orders.status.changed| MQ
    MQ --> Notify[NotificationService]
    Notify -->|SignalR group by order ID| Client
```

1. Máy khách đọc thực đơn và gửi đơn JSON qua REST tới `OrderApi`.
2. API kiểm tra dữ liệu, lưu đơn ở trạng thái `Processing` cùng thông điệp outbox trong một transaction SQLite, rồi trả `202 Accepted` cùng mã đơn và URL tra cứu trạng thái. API không chờ xử lý bếp hay ước tính ETA.
3. Outbox publisher gửi thông điệp bền vững `orders.created` vào RabbitMQ. Nếu broker tạm thời chưa sẵn sàng, thông điệp vẫn nằm trong outbox để thử gửi lại.
4. `KitchenWorker` nhận từng thông điệp với ACK thủ công, gọi `Kitchen.GrpcService` để tính ETA, lưu ETA, chuyển đơn `Processing` → `Preparing` → `Ready`, rồi ACK sau khi xử lý thành công. Lỗi tạm thời được NACK và đưa lại hàng đợi; thông điệp sai định dạng bị reject không requeue.
5. Worker ghi sự kiện trạng thái vào outbox; RabbitMQ chuyển sự kiện tới `NotificationService`, dịch vụ này phát SignalR tới máy khách theo mã đơn.
6. Máy khách dùng `GET /orders/{id}` để tra cứu trạng thái và ETA mới nhất.

Các trạng thái mới: `Processing`, `Preparing`, `Ready`, `Cancelled`. `Pending` được giữ để tương thích với dữ liệu cũ. Có thể hủy đơn khi đơn còn `Processing`, `Pending` hoặc `Preparing`.

## Chạy bằng Docker và .NET

Yêu cầu .NET 10 SDK và Docker Desktop.

Ở thư mục solution, khởi động RabbitMQ:

```powershell
docker run -d `
  --name restaurant-ordering-rabbitmq `
  --hostname restaurant-ordering-rabbitmq `
  --restart unless-stopped `
  -e RABBITMQ_DEFAULT_USER=orderapp `
  -e RABBITMQ_DEFAULT_PASS=orderapp-dev-password `
  -p 5672:5672 `
  -p 15672:15672 `
  -v restaurant_ordering_rabbitmq_data:/var/lib/rabbitmq `
  --health-cmd "rabbitmq-diagnostics -q ping" `
  --health-interval 10s `
  --health-timeout 5s `
  --health-retries 6 `
  rabbitmq:4-management

# Dừng RabbitMQ: docker stop restaurant-ordering-rabbitmq
# Chạy lại:       docker start restaurant-ordering-rabbitmq
```

Mở năm terminal và chạy theo thứ tự bên dưới. `OrderApi` áp dụng migration SQLite khi khởi động; các tiến trình khác dùng chung cơ sở dữ liệu. `KitchenWorker` gọi gRPC để lấy ETA sau khi nhận đơn.

```powershell
dotnet run --project src/Kitchen.GrpcService
```

```powershell
dotnet run --project src/OrderApi
```

```powershell
dotnet run --project src/KitchenWorker
```

```powershell
dotnet run --project src/NotificationService
```

```powershell
dotnet run --project src/OrderClient -- http://localhost:5258 http://localhost:5270
```

API tự áp dụng EF migrations khi khởi động. Mặc định SQLite nằm ở `src/OrderApi/restaurant.db`; đặt biến môi trường `ORDER_DB_PATH` để chọn vị trí khác. RabbitMQ dùng `localhost:5672`; trang quản trị local là `http://localhost:15672` với tài khoản `orderapp` / `orderapp-dev-password`.

## Giao diện web

Sau khi khởi động RabbitMQ, OrderApi, KitchenWorker và NotificationService, mở http://localhost:5258 trong trình duyệt. Trang được phục vụ trực tiếp bởi OrderApi.

- Đặt món: tìm/lọc món, chỉnh số lượng trong giỏ, gửi đơn, nhận mã đơn ngay qua HTTP 202, theo dõi trạng thái và hủy đơn khi còn Processing, Pending hoặc Preparing.
- Bảng bếp: xem đơn theo bốn trạng thái; dữ liệu lấy bằng GraphQL, cập nhật trạng thái nhận qua SignalR.
- Đơn mới được làm mới định kỳ; trạng thái của đơn đang theo dõi được đẩy trực tiếp qua SignalR.

SignalR JavaScript client được phục vụ từ tệp cục bộ. Nếu NotificationService chưa chạy, trang vẫn dùng REST và đồng bộ trạng thái dự phòng.

## API

- `GET /menu`, `GET /menu/{id}`
- `POST /orders` → `202 Accepted` cùng mã đơn và URL tra cứu
- `GET /orders`, `GET /orders?status=Preparing`
- `GET /orders/{id}`
- `PUT /orders/{id}/status`
- `POST /orders/{id}/cancel`
- `GET /health`, `GET /api/info`

SignalR hub: `http://localhost:5270/hubs/orders`. Client gọi `WatchOrder(orderId)` để nhận `OrderStatusChanged` cho đơn đó.
## GraphQL (Chương 4)

OrderApi cung cấp GraphQL tại `POST http://localhost:5258/graphql`, dùng cùng dữ liệu SQLite với REST. REST vẫn dùng để tạo/hủy/cập nhật đơn; GraphQL bổ sung cách truy vấn linh hoạt theo các trường màn hình cần.

Các query root hiện có: `menu`, `orders` và `orderById(id: Int!)`.

Ví dụ lấy thực đơn gọn:

```graphql
query CompactMenu {
  menu {
    id
    name
    price
  }
}
```

Ví dụ bảng điều khiển bếp:

```graphql
query KitchenDashboard {
  orders {
    id
    customerName
    status
    totalAmount
    items {
      menuItemName
      quantity
      lineTotal
    }
  }
}
```

Chạy máy khách mẫu sau khi OrderApi đang chạy:

```powershell
dotnet run --project src/OrderGraphqlClient -- http://localhost:5258
```

Máy khách gửi hai truy vấn tới cùng `/graphql`; phản hồi chỉ chứa các trường được chọn. Trường không có trong schema sẽ bị GraphQL từ chối với lỗi validation.


### Thử hàng đợi khi worker dừng

1. Khởi động RabbitMQ và `OrderApi`, nhưng tạm dừng `KitchenWorker`.
2. Gửi đơn mới. API trả `202 Accepted`; `GET /orders/{id}` cho thấy `Processing`.
3. Gửi thêm đơn; chúng nằm chờ trong RabbitMQ/outbox trong lúc worker dừng.
4. Khởi động lại `KitchenWorker`. Worker xử lý lần lượt, cập nhật ETA và trạng thái; kiểm tra bằng REST hoặc giao diện.
## Đối chiếu sáu chương mẫu

- **Chương 1:** tách máy khách–máy chủ, REST request–response và trao đổi sự kiện bất đồng bộ qua RabbitMQ.
- **Chương 2:** tài nguyên REST, route/query/body, DTO riêng, kiểm tra dữ liệu và mã phản hồi HTTP.
- **Chương 3:** client kết nối SignalR, theo dõi theo mã đơn, tự kết nối lại và nhận sự kiện trạng thái do server đẩy.
- **Chương 4:** bổ sung GraphQL cho truy vấn thực đơn và đơn hàng; client chọn trường theo từng màn hình, REST tiếp tục xử lý các thao tác thay đổi trạng thái.
- **Chương 5:** giao tiếp nội bộ với `Kitchen.GrpcService` dùng `.proto`, stub sinh tự động, deadline, cancellation và xử lý lỗi gRPC.
- **Chương 6:** API trả `202 Accepted` sau khi lưu đơn + outbox; RabbitMQ giữ thông điệp bền vững, `KitchenWorker` xử lý nền với ACK/NACK thủ công, gọi gRPC lấy ETA và cập nhật trạng thái; API REST cho phép tra cứu.

## gRPC nội bộ và xử lý hàng đợi (Chương 5–6)

`Kitchen.GrpcService` dùng hợp đồng `src/Kitchen.GrpcService/Protos/kitchen-estimation.proto`; dịch vụ triển khai server stub còn `KitchenWorker` sử dụng client stub sinh từ cùng tệp `.proto`. Luồng REST/JSON tiếp nhận đơn bất đồng bộ. `KitchenWorker` gọi unary gRPC/Protocol Buffers sau khi đọc thông điệp RabbitMQ; các trường `estimatedPreparationMinutes`, `kitchenNote` và `kitchenService` được lưu trong SQLite rồi đọc qua `GET /orders/{id}`.

Worker đặt deadline theo `KitchenGrpc:DeadlineSeconds` (mặc định 2 giây) và truyền cancellation token khi gọi gRPC. Nếu gRPC lỗi tạm thời, worker NACK để RabbitMQ giao lại thông điệp; đơn đã tiếp nhận vẫn được lưu và tra cứu qua REST. Địa chỉ dịch vụ cấu hình tại `KitchenGrpc:Address`; cổng HTTP/2 của dịch vụ bếp cấu hình tại `KitchenGrpc:Port` (mặc định 5301). Tham số `Kitchen:EstimateDelayMilliseconds` có thể dùng để mô phỏng xử lý chậm.

Chạy `Kitchen.GrpcService` trước `KitchenWorker` để worker có thể tính ETA khi nhận đơn.

```powershell
dotnet run --project src/Kitchen.GrpcService
```

```powershell
dotnet run --project src/OrderApi
```

Gửi thử từ PowerShell:

```powershell
Invoke-RestMethod -Method Post -Uri http://localhost:5258/orders -ContentType 'application/json' -Body '{"customerName":"Demo gRPC","items":[{"menuItemId":1,"quantity":2}]}'
```

API trả `202 Accepted` cùng `{ "orderId": ..., "status": "Processing", "statusUrl": "/orders/{id}" }`. Sau khi worker xử lý, dùng `GET http://localhost:5258/orders/{id}` để xem trạng thái và các trường ETA.
