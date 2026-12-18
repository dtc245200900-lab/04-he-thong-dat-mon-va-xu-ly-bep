# Hệ thống đặt món và xử lý tại bếp

## Luồng xử lý

```mermaid
flowchart LR
    Client[OrderClient / Web] -->|REST JSON| API[OrderApi]
    API -->|protobuf unary RPC: estimate| Grpc[Kitchen.GrpcService]
    Grpc -->|estimate + kitchen note| API
    API -->|Order + outbox transaction| DB[(SQLite)]
    API -->|orders.created| MQ[(RabbitMQ)]
    MQ --> Kitchen[KitchenWorker]
    Kitchen -->|Status + outbox| DB
    Kitchen -->|orders.status.changed| MQ
    MQ --> Notify[NotificationService]
    Notify -->|SignalR group by order ID| Client
```

1. Máy khách đọc thực đơn và gửi đơn JSON qua REST tới `OrderApi`.
2. Trước khi lưu đơn, `OrderApi` chuyển các dòng món sang protobuf và gọi `Kitchen.GrpcService` bằng unary gRPC để lấy thời gian chuẩn bị dự kiến.
3. Khi nhận được ước tính, `OrderApi` lưu đơn `Pending` cùng outbox trong một transaction SQLite rồi trả kết quả 201 JSON. Nếu gRPC lỗi hoặc quá deadline, API trả 503/504 và không tạo đơn.
4. `OrderApi` publish sự kiện bền vững vào RabbitMQ; outbox thử lại nếu broker tạm thời chưa sẵn sàng.
5. `KitchenWorker` nhận từng đơn, chuyển `Pending` → `Preparing` → `Ready`, rồi ghi sự kiện trạng thái vào outbox.
6. `KitchenWorker` publish sự kiện trạng thái vào RabbitMQ.
7. `NotificationService` nhận sự kiện và gửi SignalR tới client đang theo dõi đúng mã đơn.

Các trạng thái được hỗ trợ: `Pending`, `Preparing`, `Ready`, `Cancelled`. Có thể hủy đơn bằng `POST /orders/{id}/cancel` khi đơn còn `Pending` hoặc `Preparing`.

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

Mở năm terminal và chạy theo thứ tự bên dưới. Khởi động dịch vụ gRPC trước OrderApi. API khởi tạo hoặc cập nhật schema SQLite trước khi các service còn lại dùng chung cơ sở dữ liệu.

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

- Đặt món: tìm/lọc món, chỉnh số lượng trong giỏ, gửi đơn, theo dõi trạng thái và hủy đơn khi còn Pending hoặc Preparing.
- Bảng bếp: xem đơn theo bốn trạng thái; dữ liệu lấy bằng GraphQL, cập nhật trạng thái nhận qua SignalR.
- Đơn mới được làm mới định kỳ; trạng thái của đơn đang theo dõi được đẩy trực tiếp qua SignalR.

Trình duyệt tải SignalR JavaScript client từ jsDelivr. Nếu không tải được thư viện hoặc NotificationService chưa chạy, trang vẫn dùng REST và đồng bộ trạng thái dự phòng.

## API

- `GET /menu`, `GET /menu/{id}`
- `POST /orders`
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

## Đối chiếu năm chương mẫu

- **Chương 1:** tách máy khách–máy chủ, REST request–response và trao đổi sự kiện bất đồng bộ qua RabbitMQ.
- **Chương 2:** tài nguyên REST, route/query/body, DTO riêng, kiểm tra dữ liệu và mã phản hồi HTTP.
- **Chương 3:** client kết nối SignalR, theo dõi theo mã đơn, tự kết nối lại và nhận sự kiện trạng thái do server đẩy.
- **Chương 4:** bổ sung GraphQL cho truy vấn thực đơn và đơn hàng; client chọn trường theo từng màn hình, REST tiếp tục xử lý các thao tác thay đổi trạng thái.
- **Chương 5:** `OrderApi` giữ API REST hướng máy khách, còn giao tiếp nội bộ với `Kitchen.GrpcService` dùng `.proto`, stub sinh tự động, deadline, cancellation và xử lý `RpcException`.

## gRPC nội bộ (Chương 5)

`Kitchen.GrpcService` dùng hợp đồng `src/Kitchen.GrpcService/Protos/kitchen-estimation.proto`; dịch vụ triển khai server stub còn `OrderApi` sinh client stub từ cùng tệp `.proto`. Luồng tạo đơn giữ nguyên REST/JSON ở phía máy khách, gọi unary gRPC/Protocol Buffers nội bộ để lấy ước tính thời gian chuẩn bị, rồi bổ sung `estimatedPreparationMinutes`, `kitchenNote` và `kitchenService` vào phản hồi REST.

Mọi lời gọi đều đặt deadline theo `KitchenGrpc:DeadlineSeconds` (mặc định 2 giây) và truyền cancellation token của HTTP request. Deadline trả HTTP 504; lỗi `Unavailable` tức thời trả HTTP 503. Khi dịch vụ dừng và kết nối không thể hoàn tất trước deadline, gRPC có thể kết thúc bằng `DeadlineExceeded` (HTTP 504). Các lỗi này xảy ra trước transaction lưu đơn. Địa chỉ dịch vụ cấu hình tại `KitchenGrpc:Address`; cổng HTTP/2 của dịch vụ bếp cấu hình tại `KitchenGrpc:Port` (mặc định 5301). Tham số `Kitchen:EstimateDelayMilliseconds` có thể dùng để mô phỏng xử lý chậm khi thực hành deadline.

Chạy riêng lát cắt REST → gRPC bằng hai terminal (không cần RabbitMQ để kiểm tra lời gọi ước tính):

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

Kết quả có các trường `estimatedPreparationMinutes`, `kitchenNote` và `kitchenService`. Nếu muốn chạy toàn bộ luồng trạng thái bất đồng bộ của các chương trước, khởi động thêm RabbitMQ, `KitchenWorker` và `NotificationService` như hướng dẫn phía trên.
