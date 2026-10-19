# .rules/nunit.md — Viết test với NUnit

> Áp dụng cho mọi file trong `tests/`.
> **Dự án dùng NUnit, không phải xUnit.** AI mặc định viết xUnit vì phổ biến hơn
> trong dữ liệu huấn luyện — phải chuyển đổi.

## Bảng chuyển đổi

| xUnit (SAI ở repo này) | NUnit (đúng) |
| --- | --- |
| `[Fact]` | `[Test]` |
| `[Theory]` + `[InlineData(1, 2)]` | `[TestCase(1, 2)]` |
| `[Theory]` + `[MemberData]` | `[TestCaseSource(nameof(Cases))]` |
| constructor = setup | `[SetUp]` (mỗi test) / `[OneTimeSetUp]` (mỗi fixture) |
| `IDisposable.Dispose()` | `[TearDown]` / `[OneTimeTearDown]` |
| `Assert.Equal(expected, actual)` | `Assert.That(actual, Is.EqualTo(expected))` |
| `Assert.True(x)` | `Assert.That(x, Is.True)` |
| `Assert.Throws<T>(() => ...)` | `Assert.That(() => ..., Throws.TypeOf<T>())` |
| `Assert.Contains(x, list)` | `Assert.That(list, Does.Contain(x))` |

Class test: `[TestFixture]`, `public`.

## 🔴 Bẫy lớn nhất: NUnit dùng lại instance của test class

xUnit tạo **instance mới cho mỗi test**. NUnit **dùng chung một instance** cho cả fixture.
Field mutable sẽ rò rỉ trạng thái sang test khác.

```csharp
[TestFixture]
public class OrderServiceTests
{
    private List<Order> _orders = [];        // ❌ dùng chung giữa các test

    [SetUp]
    public void SetUp() => _orders = [];     // ✅ reset mỗi test
}
```

Triệu chứng: test chạy riêng thì xanh, chạy cả suite thì đỏ — hoặc ngược lại.
Đổi thứ tự test thì kết quả đổi. Loại lỗi này rất khó lần vì nó không nằm ở test đang đỏ.

**Quy tắc:** mọi state dùng chung khởi tạo lại trong `[SetUp]`, không gán ở field initializer
hay constructor. Không chia sẻ `DbContext`, mock, hay collection giữa các test.

## Quy ước

- Test async: `public async Task`. **Không bao giờ** `async void` — NUnit bỏ qua im lặng
- Nhiều assert liên quan → `Assert.Multiple(() => { ... })` để thấy hết lỗi trong một lần chạy
- Đặt tên **tiếng Anh** (ADR-015): `MethodName_Condition_ExpectedResult`
  ví dụ `CreateOrder_WhenCartIsEmpty_ReturnsFailure`
- Thông báo trong `Assert.That(..., message)` cũng tiếng Anh
- Test kiểm tra **behaviour**, không kiểm tra implementation.
  Đổi cách làm mà giữ nguyên kết quả → test vẫn phải xanh
- Không hardcode dữ liệu test rải rác → dùng builder hoặc `[TestCaseSource]`

## Integration test đụng SQL Server

- Dựng DB trong `[OneTimeSetUp]`, dọn trong `[OneTimeTearDown]`
- Mỗi fixture dùng database hoặc schema riêng nếu chạy song song
- Dùng database thật (LocalDB / Testcontainers), **không mock `DbContext`** —
  mock DbContext không bắt được lỗi query, lỗi mapping, lỗi constraint
- Reset dữ liệu giữa các test bằng transaction rollback hoặc Respawn

### 🔴 Integration test không bao giờ chạy trên database dev

- Integration test dùng database riêng **`{TênDb}_IntegrationTests`**, chuỗi kết nối đặt trong factory dùng chung
  (`CustomWebApplicationFactory`) — không dùng `DefaultConnection` của dev.
- Database test được **xoá và migrate lại một lần ở đầu mỗi lần chạy test** (`[SetUpFixture]` cấp assembly:
  `EnsureDeleted` rồi `Migrate`) — mỗi lần chạy bắt đầu từ trạng thái sạch, dữ liệu cũ không làm test xanh/đỏ giả.
- Giữa các test **không reset dữ liệu**; mỗi test tự tạo dữ liệu riêng (email chứa `Guid`) để không đụng nhau.
- Cùng nguyên tắc với Redis: factory dùng chung đặt `Redis:KeyPrefix` riêng cho mỗi lần chạy (ADR-018).
- Tài khoản admin cho test lấy từ cấu hình `SeedAdmin` mà factory đặt — không phụ thuộc giá trị trong code.

## Test bắt buộc phải có: AutoMapper config

Đây là test rẻ nhất và giá trị nhất khi dùng AutoMapper. Nó biến lỗi mapping từ
*lỗi lúc chạy* thành *lỗi lúc chạy test*:

```csharp
[TestFixture]
public class MappingProfileTests
{
    private IMapper _mapper = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        // AutoMapper 15+ bắt buộc ILoggerFactory (ADR-006)
        var config = new MapperConfiguration(
            cfg => cfg.AddMaps(typeof(Application.AssemblyMarker).Assembly),
            NullLoggerFactory.Instance);
        _mapper = config.CreateMapper();
    }

    [Test]
    public void MappingConfiguration_ShouldBeValid()
        => _mapper.ConfigurationProvider.AssertConfigurationIsValid();
}
```

> **🔴 Phạm vi kiểm tra của `AssertConfigurationIsValid()` (ADR-006):**
> Test này chỉ kiểm tra tính hợp lệ của các cấu hình mapping **đã được nạp** (bắt được: đổi tên
> property ở DTO mà quên sửa Profile, field đích không có nguồn map).
> Nó **không tự chứng minh**:
> - Không có map DTO → Entity (cấm theo ADR-006, cần review hoặc custom convention test).
> - Không thiếu profile do lỗi assembly scanning / discovery.
> - `ProjectTo` dịch được sang SQL Server.
> - Code không dùng mapping sai ranh giới kiến trúc.
>
> Vì vậy, cần thêm integration test cho các DTO dùng `ProjectTo` trên database thật để bắt trường hợp
> `ForMember` không dịch được sang SQL Server, và duy trì quy tắc tài liệu + review cho chiều mapping.

## Phủ theo spec

Feature có `SPEC.md`: mỗi mục trong *Tiêu chí nghiệm thu* phải có ít nhất một test,
và mỗi yêu cầu `WHERE ...` (xử lý lỗi) phải có một test riêng.
Chỉ test happy path là chưa xong.

## Checklist trước khi báo xong

- [ ] Dùng `[Test]` / `[TestCase]`, không `[Fact]` / `[Theory]`
- [ ] State dùng chung được reset trong `[SetUp]`
- [ ] Không có `async void`
- [ ] Chạy `dotnet test` **hai lần liên tiếp** — kết quả giống nhau
- [ ] Mỗi Acceptance Criteria trong spec có test tương ứng
- [ ] Mỗi nhánh lỗi có test riêng

> Nếu dự án dùng FluentAssertions: pin **v7.x**. Từ v8 chuyển license thương mại
> (miễn phí cho non-commercial) — cùng lý do phải pin MediatR.
