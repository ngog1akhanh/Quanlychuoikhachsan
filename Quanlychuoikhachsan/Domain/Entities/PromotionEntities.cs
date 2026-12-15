// Mục Khuyến mãi theo đợt (03/12/2026) – bảng tạo trong Database/Install/hotel_management_full.sql (khối "-- SOURCE: add_promotion_campaigns.sql").
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Quanlychuoikhachsan.Domain.Entities;

/// <summary>Đợt khuyến mãi (chiến dịch): ngày, thứ áp dụng, mức ưu tiên và bật/tắt chung cho mọi hình thức trong đợt.</summary>
[Table("dot_khuyen_mai")]
[Index(nameof(MaDot), IsUnique = true)]
public sealed class DotKhuyenMai : EntityBase
{
    [Column("ma_dot"), MaxLength(40)]
    public string MaDot { get; set; } = null!;
    [Column("ten_dot"), MaxLength(150)]
    public string TenDot { get; set; } = null!;
    [Column("tu_ngay")]
    public DateOnly TuNgay { get; set; }
    [Column("den_ngay")]
    public DateOnly DenNgay { get; set; }
    /// <summary>Các thứ áp dụng "1,2,...,7" (1 = thứ Hai, 7 = Chủ nhật).</summary>
    [Column("thu_ap_dung"), MaxLength(20)]
    public string ThuApDung { get; set; } = "1,2,3,4,5,6,7";
    [Column("muc_uu_tien")]
    public int MucUuTien { get; set; } = 10;
    [Column("mo_ta"), MaxLength(1000)]
    public string? MoTa { get; set; }
    [Column("trang_thai"), MaxLength(20)]
    public string TrangThai { get; set; } = "HOAT_DONG";
    /// <summary>CONG_KHAI: hiện trên web, khách tự chọn / nhập mã. NOI_BO: chỉ lễ tân / quản lý áp dụng tại quầy (bồi thường, hợp đồng tour...).</summary>
    [Column("pham_vi"), MaxLength(20)]
    public string PhamVi { get; set; } = "CONG_KHAI";
    /// <summary>Có giá trị: đợt chỉ áp dụng cho booking của đúng khách hàng này (công ty tour / đối tác ký hợp đồng giá).</summary>
    [Column("khach_hang_id")]
    public long? KhachHangId { get; set; }
    [Column("created_at")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [Column("updated_at")]
    public DateTime? UpdatedAt { get; set; }
    public ICollection<ChinhSachGia> HinhThuc { get; set; } = [];
}

/// <summary>Dịch vụ tặng kèm một hình thức khuyến mãi (Ưu đãi / Đơn nhóm).</summary>
[Table("qua_tang_khuyen_mai")]
public sealed class QuaTangKhuyenMai : EntityBase
{
    [Column("chinh_sach_gia_id")]
    public long ChinhSachGiaId { get; set; }
    [Column("dich_vu_id")]
    public long DichVuId { get; set; }
    /// <summary>MOI_BOOKING / MOI_PHONG / MOI_KHACH (cả kỳ ở) · MOI_DEM / MOI_PHONG_MOI_DEM / MOI_KHACH_MOI_DEM (mỗi ngày).</summary>
    [Column("cach_tinh"), MaxLength(30)]
    public string CachTinh { get; set; } = "MOI_BOOKING";
    [Column("so_luong"), Precision(12, 2)]
    public decimal SoLuong { get; set; } = 1;
    /// <summary>Có giá trị: hạn mức tính theo lần, mỗi lần miễn phí tối đa chừng này đơn vị (vd 3 kg giặt ủi).</summary>
    [Column("toi_da_moi_lan"), Precision(12, 2)]
    public decimal? ToiDaMoiLan { get; set; }
}

/// <summary>Voucher riêng tặng khách: tự động khi trả phòng hoặc quản lý / lễ tân tặng tay. Mặc định chỉ khách được tặng dùng (ChoPhepChuyenNhuong = false).</summary>
[Table("voucher_tang")]
[Index(nameof(MaVoucher), IsUnique = true)]
public sealed class VoucherTang : EntityBase
{
    [Column("ma_voucher"), MaxLength(60)]
    public string MaVoucher { get; set; } = null!;
    /// <summary>Hình thức Voucher của đợt khuyến mãi (mức giảm, loại phòng áp dụng).</summary>
    [Column("chinh_sach_gia_id")]
    public long ChinhSachGiaId { get; set; }
    [Column("khach_hang_id")]
    public long? KhachHangId { get; set; }
    [Column("dat_phong_nguon_id")]
    public long? DatPhongNguonId { get; set; }
    /// <summary>TU_DONG (khi trả phòng đủ số đêm) hoặc THU_CONG (tặng tay, có lý do).</summary>
    [Column("cach_tang"), MaxLength(20)]
    public string CachTang { get; set; } = "THU_CONG";
    [Column("ly_do"), MaxLength(500)]
    public string? LyDo { get; set; }
    [Column("ngay_tang")]
    public DateTime NgayTang { get; set; } = DateTime.UtcNow;
    [Column("han_dung")]
    public DateOnly HanDung { get; set; }
    /// <summary>Mức giảm riêng của voucher này: GIAM_% hoặc GIAM_TIEN (mỗi đêm). Null = theo mức của hình thức Voucher trong đợt.</summary>
    [Column("kieu_giam"), MaxLength(20)]
    public string? KieuGiam { get; set; }
    [Column("gia_tri_giam"), Precision(15, 2)]
    public decimal? GiaTriGiam { get; set; }
    [Column("tai_khoan_tang_id")]
    public long? TaiKhoanTangId { get; set; }
    /// <summary>Booking đã dùng voucher (booking hủy / hết hạn / no-show thì voucher dùng lại được).</summary>
    [Column("dat_phong_su_dung_id")]
    public long? DatPhongSuDungId { get; set; }
    /// <summary>HOAT_DONG hoặc DA_THU_HOI.</summary>
    [Column("trang_thai"), MaxLength(20)]
    public string TrangThai { get; set; } = "HOAT_DONG";
    /// <summary>
    /// 05/12/2026: true = voucher trao tay / in giấy, ai có mã cũng dùng được (mã được ghi trong thông báo / email).
    /// false (mặc định) = voucher nằm trong "ví" của khách được tặng (bồi thường, cảm ơn khi ở đủ đêm): chỉ đúng khách đó dùng,
    /// thông báo / email không ghi mã, khách chọn voucher trong danh sách khi đặt phòng.
    /// </summary>
    [Column("cho_phep_chuyen_nhuong")]
    public bool ChoPhepChuyenNhuong { get; set; }
}
