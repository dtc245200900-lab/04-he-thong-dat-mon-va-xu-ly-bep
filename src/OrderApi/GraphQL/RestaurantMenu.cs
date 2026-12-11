using Order.Contracts;

namespace OrderApi.GraphQL;

public static class RestaurantMenu
{
    public static IReadOnlyList<MenuItemDto> Items { get; } = new MenuItemDto[]
    {
        new(1, "Pho bo", "Mon nuoc", "Pho bo truyen thong", 45000m),
        new(2, "Pho ga", "Mon nuoc", "Pho ga nuoc dung thanh ngot", 40000m),
        new(3, "Bun bo Hue", "Mon nuoc", "Bun bo Hue cay cay", 50000m),
        new(4, "Bun rieu cua", "Mon nuoc", "Bun rieu cua dong", 40000m),
        new(5, "Mi Quang", "Mon nuoc", "Mi Quang tom thit", 45000m),
        new(6, "Hu tieu Nam Vang", "Mon nuoc", "Hu tieu day du topping", 45000m),
        new(7, "Com tam suon", "Com", "Com tam suon nuong", 40000m),
        new(8, "Com ga xoi mo", "Com", "Com ga chien gion", 50000m),
        new(9, "Com rang dua bo", "Com", "Com rang dua bo", 45000m),
        new(10, "Com chien hai san", "Com", "Com chien tom muc", 55000m),
        new(11, "Com thit kho", "Com", "Com thit kho trung", 40000m),
        new(12, "Com bo luc lac", "Com", "Bo luc lac an kem com", 60000m),
        new(13, "Mi xao bo", "Mon xao", "Mi xao bo rau cai", 45000m),
        new(14, "Mi xao hai san", "Mon xao", "Mi xao tom muc", 55000m),
        new(15, "Mien xao cua", "Mon xao", "Mien xao thit cua", 65000m),
        new(16, "Nui xao bo", "Mon xao", "Nui xao bo trung", 40000m),
        new(17, "Rau muong xao toi", "Mon xao", "Rau muong xao toi", 30000m),
        new(18, "Bo xao luc lac", "Mon xao", "Bo xao hanh tay ot chuong", 65000m),
        new(19, "Cha gio", "Mon an them", "Cha gio chien gion", 35000m),
        new(20, "Goi cuon", "Mon an them", "Goi cuon tom thit", 30000m),
        new(21, "Canh ga chien nuoc mam", "Mon an them", "Canh ga chien gion", 55000m),
        new(22, "Khoai tay chien", "Mon an them", "Khoai tay chien gion", 25000m),
        new(23, "Trung chien", "Mon an them", "Trung ga chien", 20000m),
        new(24, "Dau hu chien", "Mon an them", "Dau hu chien gion", 25000m),
        new(25, "Coca Cola", "Do uong", "Nuoc ngot Coca Cola", 15000m),
        new(26, "Tra dao", "Do uong", "Tra dao mat lanh", 25000m),
        new(27, "Tra chanh", "Do uong", "Tra chanh tuoi", 20000m),
        new(28, "Ca phe sua", "Do uong", "Ca phe sua da", 25000m),
        new(29, "Nuoc cam", "Do uong", "Nuoc cam ep tuoi", 30000m),
        new(30, "Nuoc suoi", "Do uong", "Nuoc suoi dong chai", 10000m),
        new(31, "Banh mi thit nuong", "Mon an them", "Banh mi kep thit nuong va rau song", 30000m)
    };
}
