"""Sinh Database/Scripts/seed_lich_su_3_nam.sql – dữ liệu lịch sử khoảng 3 năm cho báo cáo / thống kê.

Python chỉ sinh "ứng viên" (ngày tương đối, số đêm, khách, dịch vụ, đánh giá…) bằng random cố định (seed 2024)
nên chạy lại luôn ra cùng một file. Phần SQL tự quy ngày tương đối về lịch thật theo ngày cài đặt,
lọc theo mùa (tháng cao điểm đông khách hơn), bỏ booking trùng phòng với dữ liệu demo sẵn có, rồi tạo
booking, giá từng đêm, hóa đơn phòng/dịch vụ, thanh toán, hủy + hoàn cọc, đánh giá, phiếu nhập hàng, đợt khuyến mãi đã qua.

Chạy: python scripts/gen_seed_lich_su.py   (sau đó python scripts/build_database.py)
"""
from pathlib import Path
import random

ROOT = Path(__file__).resolve().parents[1]
OUTPUT = ROOT / "Quanlychuoikhachsan/Database/Scripts/seed_lich_su_3_nam.sql"

ROOMS = 24          # 24 phòng trong seed_demo (thứ tự theo id)
HORIZON = 1135      # số ngày tính từ mốc (đầu tháng cách đây 36 tháng) – SQL tự bỏ phần chưa tới
rnd = random.Random(2024)

HO = ["Nguyễn", "Trần", "Lê", "Phạm", "Hoàng", "Huỳnh", "Phan", "Vũ", "Võ", "Đặng", "Bùi", "Đỗ", "Hồ", "Ngô", "Dương", "Lý", "Trương", "Đinh", "Lâm", "Mai"]
DEM_NAM = ["Văn", "Minh", "Quốc", "Đức", "Thanh", "Hữu", "Gia", "Công", "Hoàng", "Tuấn"]
DEM_NU = ["Thị", "Ngọc", "Thu", "Thanh", "Phương", "Mỹ", "Khánh", "Bảo", "Hồng", "Kim"]
TEN_NAM = ["An", "Bình", "Cường", "Dũng", "Hải", "Hiếu", "Huy", "Khang", "Khoa", "Long", "Nam", "Phúc", "Quân", "Sơn", "Tài", "Thắng", "Trung", "Tú", "Việt", "Vinh"]
TEN_NU = ["Anh", "Châu", "Diệp", "Giang", "Hà", "Hạnh", "Hương", "Lan", "Linh", "Mai", "My", "Ngân", "Nhi", "Oanh", "Phương", "Quyên", "Thảo", "Trang", "Uyên", "Vy"]
FOREIGN = ["John Miller", "Sarah Johnson", "David Brown", "Emma Wilson", "Lucas Martin", "Sophie Dubois", "Hiroshi Tanaka", "Yuki Yamamoto",
           "Kim Min-jun", "Park Ji-woo", "Liam Smith", "Olivia Taylor", "Noah Anderson", "Mia Schneider", "Chen Wei", "Wang Fang"]
TINH = ["Quận 1, TP. Hồ Chí Minh", "Quận 3, TP. Hồ Chí Minh", "Quận 7, TP. Hồ Chí Minh", "TP. Thủ Đức, TP. Hồ Chí Minh", "Quận Bình Thạnh, TP. Hồ Chí Minh",
        "Ba Đình, Hà Nội", "Cầu Giấy, Hà Nội", "Hải Châu, Đà Nẵng", "Ninh Kiều, Cần Thơ", "TP. Biên Hòa, Đồng Nai", "TP. Thủ Dầu Một, Bình Dương",
        "TP. Vũng Tàu, Bà Rịa - Vũng Tàu", "TP. Nha Trang, Khánh Hòa", "TP. Đà Lạt, Lâm Đồng", "TP. Huế, Thừa Thiên Huế", "TP. Hải Phòng"]
NO_ACCENT = str.maketrans("àáảãạăằắẳẵặâầấẩẫậèéẻẽẹêềếểễệìíỉĩịòóỏõọôồốổỗộơờớởỡợùúủũụưừứửữựỳýỷỹỵđ",
                          "aaaaaaaaaaaaaaaaaeeeeeeeeeeeiiiiiooooooooooooooooouuuuuuuuuuuyyyyyd")

REVIEWS = {
    5: ["Phòng sạch sẽ, giường êm, nhân viên rất thân thiện. Chắc chắn sẽ quay lại!",
        "Vị trí thuận tiện, buffet sáng ngon và đa dạng. Cả gia đình rất hài lòng.",
        "Lễ tân hỗ trợ nhiệt tình, nhận phòng nhanh. Phòng thơm, view đẹp.",
        "Dịch vụ spa tuyệt vời, phòng yên tĩnh, ngủ rất ngon. Đáng đồng tiền.",
        "Đi công tác ở đây rất tiện: wifi mạnh, bàn làm việc rộng, nhân viên chu đáo.",
        "Kỳ nghỉ tuyệt vời! Nhân viên nhớ cả sở thích của khách, cảm giác như ở nhà.",
        "Phòng Suite rộng rãi, sạch, tiện nghi đầy đủ. Đưa đón sân bay đúng giờ."],
    4: ["Phòng sạch, nhân viên dễ thương. Bữa sáng hơi ít món nhưng vẫn ổn.",
        "Khách sạn đẹp, giá hợp lý. Thang máy giờ cao điểm hơi phải chờ.",
        "Vị trí tốt, phòng thoáng. Wifi đôi lúc chập chờn ở tầng trên.",
        "Nhân viên thân thiện, phòng đầy đủ tiện nghi. Cách âm có thể tốt hơn.",
        "Trải nghiệm tốt, check-in nhanh. Mong khách sạn có thêm món chay buổi sáng.",
        "Phòng Family rộng, hợp gia đình có trẻ nhỏ. Hồ bơi hơi đông vào cuối tuần."],
    3: ["Phòng ổn so với giá, nhưng điều hòa hơi ồn.",
        "Nhân viên lịch sự nhưng nhận phòng phải chờ khá lâu.",
        "Vị trí đẹp nhưng phòng hơi cũ, cần bảo trì thêm."],
    2: ["Phòng có mùi ẩm, đã báo nhưng xử lý chậm.",
        "Đặt phòng hướng phố nhưng được xếp phòng hướng trong, hơi thất vọng."],
}
REPLY = {
    5: "Cảm ơn anh/chị đã tin chọn khách sạn. Rất mong được đón tiếp anh/chị lần sau!",
    4: "Cảm ơn góp ý của anh/chị, khách sạn sẽ cải thiện để phục vụ tốt hơn.",
    3: "Khách sạn xin lỗi vì trải nghiệm chưa trọn vẹn và đã chuyển góp ý đến bộ phận liên quan.",
    2: "Thành thật xin lỗi anh/chị. Bộ phận buồng phòng đã kiểm tra và khắc phục, mong có dịp phục vụ anh/chị tốt hơn.",
}


def q(s: str) -> str:
    return "'" + s.replace("\\", "\\\\").replace("'", "''") + "'"


def customers(n=180):
    rows, used = [], set()
    for i in range(1, n + 1):
        if rnd.random() < 0.1:
            name = rnd.choice(FOREIGN)
            gender = "NU" if name.split()[0] in ("Sarah", "Emma", "Sophie", "Yuki", "Park", "Olivia", "Mia", "Wang") else "NAM"
        else:
            gender = rnd.choice(["NAM", "NU"])
            name = " ".join([rnd.choice(HO), rnd.choice(DEM_NAM if gender == "NAM" else DEM_NU), rnd.choice(TEN_NAM if gender == "NAM" else TEN_NU)])
        phone = "09" + "".join(str(rnd.randrange(10)) for _ in range(8))
        while phone in used:
            phone = "09" + "".join(str(rnd.randrange(10)) for _ in range(8))
        used.add(phone)
        slug = ".".join(reversed(name.lower().translate(NO_ACCENT).replace("-", "").split()[-2:]))
        email = f"{slug}{i}@gmail.com" if rnd.random() < 0.75 else None
        birth = f"{rnd.randint(1965, 2003)}-{rnd.randint(1, 12):02d}-{rnd.randint(1, 28):02d}"
        rows.append((i, name, gender, birth, phone, email, rnd.choice(TINH)))
    return rows


def bookings():
    """Lịch từng phòng không chồng nhau: đặt đoàn (nhiều phòng cùng ngày) trước, sau đó lấp đặt lẻ."""
    busy = [bytearray(HORIZON + 20) for _ in range(ROOMS)]
    out = []  # (rooms[], off, nights)

    def free(room, off, nights):
        return all(busy[room][d] == 0 for d in range(off, off + nights))

    def take(room, off, nights):
        for d in range(off, off + nights):
            busy[room][d] = 1

    for _ in range(170):  # đoàn 2–4 phòng
        off, nights, size = rnd.randrange(0, HORIZON - 5), rnd.choice([1, 2, 2, 3, 3, 4]), rnd.choice([2, 2, 3, 3, 4])
        picks = [r for r in rnd.sample(range(ROOMS), ROOMS) if free(r, off, nights)][:size]
        if len(picks) < 2:
            continue
        for r in picks:
            take(r, off, nights)
        out.append((picks, off, nights))
    for room in range(ROOMS):
        d = rnd.randrange(0, 3)
        while d < HORIZON:
            nights = rnd.choices([1, 2, 3, 4, 5, 7], [26, 34, 21, 10, 5, 4])[0]
            if d + nights <= HORIZON and free(room, d, nights):
                take(room, d, nights)
                out.append(([room], d, nights))
                d += nights + rnd.choices([0, 1, 2], [70, 22, 8])[0]
            else:
                d += 1
    out.sort(key=lambda x: (x[1], x[0][0]))
    return out


def main():
    cust = customers()
    bks = bookings()
    pool = 20 + len(cust)  # 20 khách sẵn có + khách mới
    bk_rows, room_rows, svc_rows = [], [], []
    for k, (rooms, off, nights) in enumerate(bks, start=1):
        group = len(rooms) > 1
        st = rnd.choices(["DA_TRA", "DA_HUY", "NO_SHOW"], [91, 7, 2])[0]
        kenh = rnd.choices(["WEB", "QUAY", "DIEN_THOAI"], [48, 30, 22])[0]
        # khách quen (20% đầu danh sách) quay lại nhiều hơn
        c = rnd.randrange(0, pool // 5) if rnd.random() < 0.35 else rnd.randrange(0, pool)
        lead = rnd.choices([0, 1, 3, 7, 14, 30, 60], [8, 12, 20, 25, 18, 12, 5])[0] + rnd.randrange(0, 3)
        nv = rnd.choices(["NV002", "NV003", "NV001"], [62, 28, 10])[0]
        pt = rnd.choices(["CHUYEN_KHOAN", "THE", "TIEN_MAT", "VIETQR"], [34, 28, 24, 14])[0]
        promo = 1 if rnd.random() < 0.45 else 0       # có chọn khuyến mãi nếu đang có đợt
        late = 1 if rnd.random() < 0.06 else 0         # trả phòng trễ -> phụ thu
        rv = rv_room = rv_svc = rv_text = 0
        reply = 0
        if st == "DA_TRA" and rnd.random() < 0.32:
            rv = rnd.choices([5, 4, 3, 2], [52, 33, 11, 4])[0]
            rv_room = max(1, min(5, rv + rnd.choice([-1, 0, 0, 1])))
            rv_svc = max(1, min(5, rv + rnd.choice([-1, 0, 0, 0, 1])))
            rv_text = rnd.randrange(len(REVIEWS[rv]))
            reply = 1 if rnd.random() < (0.9 if rv <= 3 else 0.45) else 0
        bk_rows.append(f"({k},{off},{nights},{rnd.random():.4f},'{st}','{kenh}',{c},{lead},'{nv}','{pt}',{promo},{late},{rv},{rv_room},{rv_svc},{rv_text},{reply})")
        for r in rooms:
            adults = rnd.choices([1, 2, 3], [22, 66, 12])[0]
            kids = rnd.choices([0, 1, 2], [70, 22, 8])[0]
            room_rows.append(f"({k},{r},{adults},{kids})")
        if st == "DA_TRA":
            guests = sum(1 for _ in rooms) * 2
            n = 0
            if rnd.random() < 0.38:
                n += 1; svc_rows.append(f"({k},{n},'AN_SANG',{guests * rnd.randint(1, nights)},{rnd.randrange(nights)},7)")
            if rnd.random() < 0.18:
                n += 1; svc_rows.append(f"({k},{n},'GIAT_UI',{rnd.randint(2, 6)},{rnd.randrange(nights)},10)")
            if rnd.random() < 0.14:
                n += 1; svc_rows.append(f"({k},{n},'SPA_60',{rnd.randint(1, 2)},{rnd.randrange(nights)},19)")
            if rnd.random() < 0.16:
                n += 1; svc_rows.append(f"({k},{n},'DUA_DON',{rnd.randint(1, 2)},0,14)")
            if rnd.random() < 0.20:
                n += 1; svc_rows.append(f"({k},{n},'ROOM_SERVICE',{rnd.randint(1, 3)},{rnd.randrange(nights)},20)")
            if rnd.random() < 0.08:
                n += 1; svc_rows.append(f"({k},{n},'THUE_XE_MAY',{rnd.randint(1, nights)},{rnd.randrange(nights)},9)")

    def chunks(rows, size=400):
        for i in range(0, len(rows), size):
            yield rows[i:i + size]

    reviews_sql = "\nUNION ALL ".join(
        f"SELECT {score} AS diem, {i} AS stt, {q(text)} AS noi_dung, {q(REPLY[score])} AS phan_hoi"
        for score, texts in REVIEWS.items() for i, text in enumerate(texts))

    parts = [HEADER]
    parts.append("INSERT INTO _ls_kh (n, ho_ten, gioi_tinh, ngay_sinh, sdt, email, dia_chi) VALUES\n" + ",\n".join(
        f"({i},{q(name)},'{g}','{b}','{p}',{q(e) if e else 'NULL'},{q(a)})" for i, name, g, b, p, e, a in cust) + ";")
    for ch in chunks(bk_rows):
        parts.append("INSERT INTO _ls_bk (k, off, nights, r, st, kenh, cust, lead_days, nv, pt, promo, late, rv, rv_room, rv_svc, rv_text, rv_reply) VALUES\n" + ",\n".join(ch) + ";")
    for ch in chunks(room_rows, 800):
        parts.append("INSERT INTO _ls_bkr (k, room_stt, adults, kids) VALUES\n" + ",\n".join(ch) + ";")
    for ch in chunks(svc_rows, 800):
        parts.append("INSERT INTO _ls_sv (k, n, dv, qty, day_idx, hour_vn) VALUES\n" + ",\n".join(ch) + ";")
    parts.append(BODY.replace("{REVIEWS}", reviews_sql).replace("PLACEHOLDER_NUM36", ",".join(f"({i})" for i in range(37))))
    OUTPUT.write_text("\n".join(parts) + "\n", encoding="utf-8", newline="\n")
    print(f"Created {OUTPUT} ({len(bk_rows)} booking ứng viên, {len(svc_rows)} dịch vụ)")


HEADER = r"""-- ============================================================
-- DỮ LIỆU LỊCH SỬ ~3 NĂM (sinh bởi scripts/gen_seed_lich_su.py – không sửa tay, sửa script rồi sinh lại)
-- Chạy SAU các seed demo khác. Mọi mã bắt đầu bằng "LS-" (booking LS-xxxxx, hóa đơn HD-LS-/HDV-LS-, phiếu nhập LS-PN-...).
--
-- Ngày tính tương đối theo ngày cài đặt (giờ VN): từ đầu tháng cách đây 36 tháng đến hôm qua, nên lúc nào cài
-- cũng có đủ 3 năm gần nhất. Mùa cao điểm (Tết, hè, cuối năm) đông khách hơn, năm sau doanh thu cao hơn năm trước.
-- Booking trùng phòng/ngày với dữ liệu demo sẵn có sẽ được bỏ qua.
-- Gồm: ~180 khách mới; booking đã trả phòng (giá từng đêm, hóa đơn phòng + VAT, thanh toán), một ít hủy (hoàn cọc) và
-- không đến; hóa đơn dịch vụ; đánh giá + phản hồi; phiếu nhập hàng hằng tháng (chỉ phiếu + chi tiết, KHÔNG đổi tồn kho);
-- các đợt khuyến mãi đã kết thúc (Tết, hè) và booking đã dùng khuyến mãi.
-- ============================================================
SET NAMES utf8mb4 COLLATE utf8mb4_unicode_ci;
SET time_zone = '+00:00';
SET SQL_SAFE_UPDATES = 0;
SET SQL_BIG_SELECTS = 1;
SET @ls_today = DATE(UTC_TIMESTAMP() + INTERVAL 7 HOUR);
SET @ls_base = DATE_SUB(DATE_FORMAT(@ls_today, '%Y-%m-01'), INTERVAL 36 MONTH);

DROP TABLE IF EXISTS _ls_kh, _ls_bk, _ls_bkr, _ls_sv, _ls_night, _ls_num, _ls_rv, _ls_km, _ls_trung, _ls_pn, _ls_pn_line;
CREATE TABLE _ls_kh (n INT PRIMARY KEY, ho_ten VARCHAR(120), gioi_tinh VARCHAR(20), ngay_sinh DATE, sdt VARCHAR(20), email VARCHAR(150), dia_chi VARCHAR(255))
    ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
CREATE TABLE _ls_bk (k INT PRIMARY KEY, off INT, nights INT, r DOUBLE, st VARCHAR(20), kenh VARCHAR(20), cust INT, lead_days INT,
    nv VARCHAR(20), pt VARCHAR(30), promo TINYINT, late TINYINT, rv TINYINT, rv_room TINYINT, rv_svc TINYINT, rv_text INT, rv_reply TINYINT,
    ngay_nhan DATE NULL, keep_it TINYINT DEFAULT 0, dp_id BIGINT NULL, km_id BIGINT NULL, km_pct DECIMAL(5,2) DEFAULT 0,
    KEY (dp_id)) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
CREATE TABLE _ls_bkr (k INT, room_stt INT, adults INT, kids INT, phong_id BIGINT NULL, ct_id BIGINT NULL, PRIMARY KEY (k, room_stt))
    ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
CREATE TABLE _ls_sv (k INT, n INT, dv VARCHAR(40), qty DECIMAL(12,2), day_idx INT, hour_vn INT, PRIMARY KEY (k, n))
    ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
"""

BODY = r"""
-- 1. Khách hàng mới -------------------------------------------------------------------------------------------
INSERT IGNORE INTO khach_hang (ma_khach_hang, ho_ten, gioi_tinh, ngay_sinh, so_dien_thoai, email, dia_chi, created_at, updated_at)
SELECT CONCAT('KHLS', LPAD(n, 3, '0')), ho_ten, gioi_tinh, ngay_sinh, sdt, email, dia_chi,
       DATE_ADD(@ls_base, INTERVAL n * 5 DAY), DATE_ADD(@ls_base, INTERVAL n * 5 DAY)
FROM _ls_kh;

-- 2. Quy ngày thật, lọc theo mùa + tăng trưởng, bỏ phần chưa tới và booking trùng phòng với dữ liệu sẵn có ---------
UPDATE _ls_bk SET ngay_nhan = DATE_ADD(@ls_base, INTERVAL off DAY);
UPDATE _ls_bkr x JOIN (SELECT id, ROW_NUMBER() OVER (ORDER BY id) - 1 AS stt FROM phong) p ON p.stt = x.room_stt SET x.phong_id = p.id;
-- Hệ số mùa theo tháng nhận phòng (Tết, hè, cuối năm cao), tăng trưởng ~0,7%/tháng gần đây hơn.
UPDATE _ls_bk SET keep_it = 1
WHERE DATE_ADD(ngay_nhan, INTERVAL nights DAY) < @ls_today
  AND r < ELT(MONTH(ngay_nhan), 0.66, 0.80, 0.55, 0.64, 0.70, 0.86, 0.92, 0.88, 0.58, 0.60, 0.66, 0.84)
          * (1 - 0.007 * TIMESTAMPDIFF(MONTH, ngay_nhan, @ls_today));
UPDATE _ls_bk SET keep_it = 0 WHERE k IN (SELECT k FROM _ls_bkr WHERE phong_id IS NULL);
CREATE TABLE _ls_trung (k INT PRIMARY KEY) ENGINE = InnoDB;
INSERT IGNORE INTO _ls_trung (k)
SELECT DISTINCT b.k
FROM _ls_bk b
JOIN _ls_bkr br ON br.k = b.k
JOIN chi_tiet_dat_phong ct ON ct.phong_id = br.phong_id
JOIN dat_phong d ON d.id = ct.dat_phong_id
WHERE b.keep_it = 1 AND d.trang_thai NOT IN ('DA_HUY', 'HET_HAN')
  AND d.du_kien_nhan < TIMESTAMP(DATE_ADD(b.ngay_nhan, INTERVAL b.nights DAY), '05:00:00')
  AND d.du_kien_tra > TIMESTAMP(b.ngay_nhan, '07:00:00');
UPDATE _ls_bk SET keep_it = 0 WHERE k IN (SELECT k FROM _ls_trung);
DELETE FROM _ls_bkr WHERE k IN (SELECT k FROM _ls_bk WHERE keep_it = 0);
DELETE FROM _ls_sv WHERE k IN (SELECT k FROM _ls_bk WHERE keep_it = 0);
DELETE FROM _ls_bk WHERE keep_it = 0;

-- 3. Đợt khuyến mãi đã kết thúc: Tết (15/01–28/02) và Hè (01/06–31/08) của các năm đã qua --------------------------
CREATE TABLE _ls_km (ma VARCHAR(30) PRIMARY KEY, ten VARCHAR(150), tu DATE, den DATE, pct DECIMAL(5,2), mo_ta VARCHAR(500))
    ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_unicode_ci;
INSERT INTO _ls_km
SELECT CONCAT(x.ma, y.nam), CONCAT(x.ten, ' ', y.nam), STR_TO_DATE(CONCAT(y.nam, x.tu), '%Y-%m-%d'), STR_TO_DATE(CONCAT(y.nam, x.den), '%Y-%m-%d'), x.pct, x.mo_ta
FROM (SELECT YEAR(@ls_today) - 3 AS nam UNION ALL SELECT YEAR(@ls_today) - 2 UNION ALL SELECT YEAR(@ls_today) - 1 UNION ALL SELECT YEAR(@ls_today)) y
JOIN (SELECT 'TET' AS ma, 'Đón Tết' AS ten, '-01-15' AS tu, '-02-28' AS den, 12 AS pct, 'Giảm 12% tiền phòng dịp Tết, tặng buffet sáng.' AS mo_ta
      UNION ALL SELECT 'HE', 'Chào hè', '-06-01', '-08-31', 10, 'Giảm 10% tiền phòng mùa hè, tặng buffet sáng.') x
WHERE STR_TO_DATE(CONCAT(y.nam, x.den), '%Y-%m-%d') < @ls_today
  AND STR_TO_DATE(CONCAT(y.nam, x.tu), '%Y-%m-%d') >= @ls_base;

INSERT INTO dot_khuyen_mai (ma_dot, ten_dot, tu_ngay, den_ngay, thu_ap_dung, muc_uu_tien, mo_ta, trang_thai)
SELECT CONCAT('LS_', ma), ten, tu, den, '1,2,3,4,5,6,7', 10, mo_ta, 'HOAT_DONG' FROM _ls_km
WHERE NOT EXISTS (SELECT 1 FROM dot_khuyen_mai d WHERE d.ma_dot = CONCAT('LS_', _ls_km.ma));
INSERT INTO chinh_sach_gia (ma_chinh_sach, ten_chinh_sach, tu_ngay, den_ngay, muc_uu_tien, mo_ta, trang_thai, loai_khuyen_mai, dot_khuyen_mai_id)
SELECT CONCAT('LS_', k.ma, '_UD'), CONCAT(k.ten, ' · Ưu đãi'), k.tu, k.den, 10, k.mo_ta, 'HOAT_DONG', 'UU_DAI', d.id
FROM _ls_km k JOIN dot_khuyen_mai d ON d.ma_dot = CONCAT('LS_', k.ma)
WHERE NOT EXISTS (SELECT 1 FROM chinh_sach_gia c WHERE c.ma_chinh_sach = CONCAT('LS_', k.ma, '_UD'));
INSERT IGNORE INTO chinh_sach_gia_thu (chinh_sach_gia_id, thu)
SELECT c.id, t.thu FROM chinh_sach_gia c
JOIN (SELECT 1 AS thu UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4 UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7) t
WHERE c.ma_chinh_sach LIKE 'LS\_%\_UD';
INSERT INTO chi_tiet_chinh_sach_gia (chinh_sach_gia_id, loai_phong_id, kieu_dieu_chinh, gia_tri)
SELECT c.id, l.id, 'GIAM_%', k.pct
FROM _ls_km k JOIN chinh_sach_gia c ON c.ma_chinh_sach = CONCAT('LS_', k.ma, '_UD') JOIN loai_phong l
WHERE NOT EXISTS (SELECT 1 FROM chi_tiet_chinh_sach_gia d WHERE d.chinh_sach_gia_id = c.id AND d.loai_phong_id = l.id);
INSERT INTO qua_tang_khuyen_mai (chinh_sach_gia_id, dich_vu_id, cach_tinh, so_luong, toi_da_moi_lan)
SELECT c.id, s.id, 'MOI_KHACH_MOI_DEM', 1, NULL
FROM _ls_km k JOIN chinh_sach_gia c ON c.ma_chinh_sach = CONCAT('LS_', k.ma, '_UD') JOIN dich_vu s ON s.ma_dich_vu = 'AN_SANG'
WHERE NOT EXISTS (SELECT 1 FROM qua_tang_khuyen_mai g WHERE g.chinh_sach_gia_id = c.id);
-- Booking đã trả phòng, có chọn khuyến mãi, nhận phòng trong đợt -> dùng ưu đãi của đợt.
UPDATE _ls_bk b
JOIN _ls_km k ON b.ngay_nhan BETWEEN k.tu AND k.den
JOIN chinh_sach_gia c ON c.ma_chinh_sach = CONCAT('LS_', k.ma, '_UD')
SET b.km_id = c.id, b.km_pct = k.pct
WHERE b.promo = 1 AND b.st = 'DA_TRA';

-- 4. Đặt phòng -------------------------------------------------------------------------------------------------
INSERT IGNORE INTO dat_phong (ma_dat_phong, khach_hang_id, ngay_dat, du_kien_nhan, du_kien_tra, so_nguoi_lon, so_tre_em, kenh_dat, trang_thai,
                              contact_name, contact_phone, contact_email, khuyen_mai_id, created_at, updated_at)
SELECT CONCAT('LS-', LPAD(b.k, 5, '0')), kh.id,
       TIMESTAMP(DATE_SUB(b.ngay_nhan, INTERVAL b.lead_days DAY), MAKETIME(b.k % 6, (b.k * 7) % 60, 0)),
       TIMESTAMP(b.ngay_nhan, '07:00:00'), TIMESTAMP(DATE_ADD(b.ngay_nhan, INTERVAL b.nights DAY), '05:00:00'),
       (SELECT SUM(adults) FROM _ls_bkr r WHERE r.k = b.k), (SELECT SUM(kids) FROM _ls_bkr r WHERE r.k = b.k),
       b.kenh, b.st, kh.ho_ten, kh.so_dien_thoai, kh.email, b.km_id,
       TIMESTAMP(DATE_SUB(b.ngay_nhan, INTERVAL b.lead_days DAY), MAKETIME(b.k % 6, (b.k * 7) % 60, 0)),
       TIMESTAMP(DATE_ADD(b.ngay_nhan, INTERVAL b.nights DAY), '05:00:00')
FROM _ls_bk b
JOIN (SELECT id, ho_ten, so_dien_thoai, email, ROW_NUMBER() OVER (ORDER BY id) - 1 AS stt FROM khach_hang) kh
  ON kh.stt = b.cust % (SELECT COUNT(*) FROM khach_hang);
UPDATE _ls_bk b JOIN dat_phong d ON d.ma_dat_phong = CONCAT('LS-', LPAD(b.k, 5, '0')) SET b.dp_id = d.id;

INSERT INTO chi_tiet_dat_phong (dat_phong_id, phong_id, so_nguoi_lon, so_tre_em, tien_phong_du_kien, nhan_phong_luc, tra_phong_luc, trang_thai)
SELECT b.dp_id, r.phong_id, LEAST(r.adults, l.so_nguoi_lon_toi_da), LEAST(r.kids, GREATEST(l.so_tre_em_toi_da, 0)), 0,
       IF(b.st = 'DA_TRA', TIMESTAMP(b.ngay_nhan, MAKETIME(7 + b.k % 4, (b.k * 13) % 60, 0)), NULL),
       IF(b.st = 'DA_TRA', TIMESTAMP(DATE_ADD(b.ngay_nhan, INTERVAL b.nights DAY), IF(b.late = 1, '08:30:00', MAKETIME(2 + b.k % 3, (b.k * 11) % 60, 0))), NULL),
       b.st
FROM _ls_bk b JOIN _ls_bkr r ON r.k = b.k JOIN phong p ON p.id = r.phong_id JOIN loai_phong l ON l.id = p.loai_phong_id
WHERE b.dp_id IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM chi_tiet_dat_phong x WHERE x.dat_phong_id = b.dp_id AND x.phong_id = r.phong_id);
UPDATE _ls_bkr r JOIN _ls_bk b ON b.k = r.k JOIN chi_tiet_dat_phong ct ON ct.dat_phong_id = b.dp_id AND ct.phong_id = r.phong_id SET r.ct_id = ct.id;

-- 5. Giá từng đêm: giá cơ bản loại phòng, +15% tối T6/T7, +10% tháng 6–8 và 12, năm trước rẻ hơn ~4%/năm, trừ khuyến mãi
CREATE TABLE _ls_num (n INT PRIMARY KEY) ENGINE = InnoDB;
INSERT INTO _ls_num VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9),(10),(11),(12),(13);
CREATE TABLE _ls_night (ct_id BIGINT, ngay DATE, gia_co_ban DECIMAL(15,2), dieu_chinh DECIMAL(15,2), km_id BIGINT NULL, PRIMARY KEY (ct_id, ngay)) ENGINE = InnoDB;
INSERT INTO _ls_night (ct_id, ngay, gia_co_ban, dieu_chinh, km_id)
SELECT r.ct_id, DATE_ADD(b.ngay_nhan, INTERVAL n.n DAY),
       ROUND(l.gia_co_ban_dem * (1 + IF(DAYOFWEEK(DATE_ADD(b.ngay_nhan, INTERVAL n.n DAY)) IN (6, 7), 0.15, 0))
                              * (1 + IF(MONTH(DATE_ADD(b.ngay_nhan, INTERVAL n.n DAY)) IN (6, 7, 8, 12), 0.10, 0))
                              * (1 - 0.04 * FLOOR(DATEDIFF(@ls_today, DATE_ADD(b.ngay_nhan, INTERVAL n.n DAY)) / 365)), -4),
       0, b.km_id
FROM _ls_bk b JOIN _ls_bkr r ON r.k = b.k JOIN _ls_num n ON n.n < b.nights
JOIN phong p ON p.id = r.phong_id JOIN loai_phong l ON l.id = p.loai_phong_id
WHERE r.ct_id IS NOT NULL;
UPDATE _ls_night x JOIN chi_tiet_dat_phong ct ON ct.id = x.ct_id JOIN dat_phong d ON d.id = ct.dat_phong_id JOIN _ls_bk b ON b.dp_id = d.id
SET x.dieu_chinh = -ROUND(x.gia_co_ban * b.km_pct / 100, -3)
WHERE b.km_id IS NOT NULL;

INSERT INTO gia_dem_dat_phong (chi_tiet_dat_phong_id, ngay_luu_tru, gia_co_ban, phu_thu_phong, chinh_sach_gia_id, tien_dieu_chinh, gia_sau_dieu_chinh)
SELECT x.ct_id, x.ngay, x.gia_co_ban, 0, x.km_id, x.dieu_chinh, x.gia_co_ban + x.dieu_chinh
FROM _ls_night x
WHERE NOT EXISTS (SELECT 1 FROM gia_dem_dat_phong g WHERE g.chi_tiet_dat_phong_id = x.ct_id AND g.ngay_luu_tru = x.ngay);

UPDATE chi_tiet_dat_phong ct
JOIN (SELECT ct_id, SUM(gia_co_ban + dieu_chinh) AS tien FROM _ls_night GROUP BY ct_id) s ON s.ct_id = ct.id
SET ct.tien_phong_du_kien = s.tien;
UPDATE dat_phong d
JOIN (SELECT ct.dat_phong_id, SUM(x.gia_co_ban) AS goc, SUM(x.gia_co_ban + x.dieu_chinh) AS tien
      FROM _ls_night x JOIN chi_tiet_dat_phong ct ON ct.id = x.ct_id GROUP BY ct.dat_phong_id) s ON s.dat_phong_id = d.id
SET d.tong_tien_phong_goc = s.goc, d.tong_tien_du_kien = s.tien;

INSERT INTO lich_su_trang_thai_dat_phong (dat_phong_id, trang_thai_cu, trang_thai_moi, ly_do, created_at)
SELECT d.id, NULL, 'BOOKED', 'Tạo đặt phòng', d.ngay_dat FROM dat_phong d JOIN _ls_bk b ON b.dp_id = d.id
WHERE NOT EXISTS (SELECT 1 FROM lich_su_trang_thai_dat_phong h WHERE h.dat_phong_id = d.id);
INSERT INTO lich_su_trang_thai_dat_phong (dat_phong_id, trang_thai_cu, trang_thai_moi, ly_do, created_at)
SELECT d.id, 'BOOKED', 'DANG_O', 'Nhận phòng', TIMESTAMP(b.ngay_nhan, '07:30:00') FROM dat_phong d JOIN _ls_bk b ON b.dp_id = d.id WHERE b.st = 'DA_TRA'
UNION ALL
SELECT d.id, 'DANG_O', 'DA_TRA', 'Trả phòng', d.du_kien_tra FROM dat_phong d JOIN _ls_bk b ON b.dp_id = d.id WHERE b.st = 'DA_TRA'
UNION ALL
SELECT d.id, 'BOOKED', b.st, IF(b.st = 'DA_HUY', 'Khách hủy đặt phòng', 'Khách không đến nhận phòng'),
       IF(b.st = 'DA_HUY', DATE_SUB(d.du_kien_nhan, INTERVAL 1 + b.k % 5 DAY), DATE_ADD(d.du_kien_nhan, INTERVAL 17 HOUR))
FROM dat_phong d JOIN _ls_bk b ON b.dp_id = d.id WHERE b.st <> 'DA_TRA';

-- 6. Hóa đơn phòng + thanh toán (booking đã trả phòng) ------------------------------------------------------------
INSERT IGNORE INTO hoa_don_phong (ma_hoa_don, dat_phong_id, nhan_vien_lap_id, ngay_lap, tien_phong, tien_phu_thu, tien_boi_thuong, tien_thue, tong_tien, trang_thai)
SELECT CONCAT('HD-LS-', LPAD(b.k, 5, '0')), d.id, nv.id, DATE_SUB(d.du_kien_tra, INTERVAL 20 - b.k % 15 MINUTE),
       d.tong_tien_du_kien, 0, 0, 0, 0, 'DA_THANH_TOAN'
FROM _ls_bk b JOIN dat_phong d ON d.id = b.dp_id JOIN nhan_vien nv ON nv.ma_nhan_vien = b.nv
WHERE b.st = 'DA_TRA';
-- Trả phòng trễ: phụ thu 30% giá đêm cuối (làm tròn 10.000đ)
UPDATE hoa_don_phong h
JOIN _ls_bk b ON h.ma_hoa_don = CONCAT('HD-LS-', LPAD(b.k, 5, '0'))
JOIN (SELECT ct.dat_phong_id, MAX(x.gia_co_ban) AS gia FROM _ls_night x JOIN chi_tiet_dat_phong ct ON ct.id = x.ct_id GROUP BY ct.dat_phong_id) g ON g.dat_phong_id = h.dat_phong_id
SET h.tien_phu_thu = ROUND(g.gia * 0.3, -4), h.ngay_lap = DATE_ADD(h.ngay_lap, INTERVAL 210 MINUTE)
WHERE b.late = 1;
UPDATE hoa_don_phong SET tien_thue = ROUND((tien_phong + tien_phu_thu) * 0.1, 0), tong_tien = ROUND((tien_phong + tien_phu_thu) * 1.1, 0)
WHERE ma_hoa_don LIKE 'HD-LS-%';

INSERT INTO chi_tiet_hoa_don_phong (hoa_don_phong_id, chi_tiet_dat_phong_id, loai_dong, noi_dung, ngay_ap_dung, so_luong, don_gia, thanh_tien)
SELECT h.id, x.ct_id, 'TIEN_PHONG', CONCAT('Phòng ', p.so_phong, ' – đêm ', DATE_FORMAT(x.ngay, '%d/%m/%Y')), x.ngay, 1,
       x.gia_co_ban + x.dieu_chinh, x.gia_co_ban + x.dieu_chinh
FROM _ls_night x
JOIN chi_tiet_dat_phong ct ON ct.id = x.ct_id
JOIN phong p ON p.id = ct.phong_id
JOIN hoa_don_phong h ON h.dat_phong_id = ct.dat_phong_id AND h.ma_hoa_don LIKE 'HD-LS-%'
WHERE NOT EXISTS (SELECT 1 FROM chi_tiet_hoa_don_phong y WHERE y.hoa_don_phong_id = h.id AND y.loai_dong = 'TIEN_PHONG');
INSERT INTO chi_tiet_hoa_don_phong (hoa_don_phong_id, loai_dong, noi_dung, so_luong, don_gia, thanh_tien)
SELECT h.id, 'PHU_THU', 'Phụ thu nhận phòng sớm / trả phòng trễ', 1, h.tien_phu_thu, h.tien_phu_thu
FROM hoa_don_phong h WHERE h.ma_hoa_don LIKE 'HD-LS-%' AND h.tien_phu_thu > 0
  AND NOT EXISTS (SELECT 1 FROM chi_tiet_hoa_don_phong y WHERE y.hoa_don_phong_id = h.id AND y.loai_dong = 'PHU_THU');
INSERT INTO chi_tiet_hoa_don_phong (hoa_don_phong_id, loai_dong, noi_dung, so_luong, don_gia, thanh_tien)
SELECT h.id, 'THUE', 'VAT 10%', 1, h.tien_thue, h.tien_thue
FROM hoa_don_phong h WHERE h.ma_hoa_don LIKE 'HD-LS-%' AND h.tien_thue > 0
  AND NOT EXISTS (SELECT 1 FROM chi_tiet_hoa_don_phong y WHERE y.hoa_don_phong_id = h.id AND y.loai_dong = 'THUE');

INSERT IGNORE INTO thanh_toan_hoa_don_phong (ma_thanh_toan, hoa_don_phong_id, nhan_vien_thu_id, phuong_thuc_id, so_tien, thoi_gian_thanh_toan,
                                             cong_thanh_toan, ma_giao_dich, trang_thai)
SELECT CONCAT('TT-', h.ma_hoa_don), h.id, h.nhan_vien_lap_id, pt.id, h.tong_tien, DATE_ADD(h.ngay_lap, INTERVAL 3 MINUTE),
       IF(b.pt = 'VIETQR', 'VIETQR', 'MANUAL'), IF(b.pt = 'TIEN_MAT', NULL, CONCAT('GD', LPAD(h.id, 8, '0'))), 'THANH_CONG'
FROM hoa_don_phong h
JOIN _ls_bk b ON h.ma_hoa_don = CONCAT('HD-LS-', LPAD(b.k, 5, '0'))
JOIN phuong_thuc_thanh_toan pt ON pt.ma_phuong_thuc = b.pt;

-- 7. Hủy phòng: cọc 30% -> yêu cầu hủy được duyệt -> hoàn cọc (hủy trước ≥3 ngày hoàn 100%, sát ngày hoàn 50%) ----------
--    Không đến (NO_SHOW): giữ tiền cọc, không hoàn.
INSERT IGNORE INTO phieu_coc (ma_phieu_coc, dat_phong_id, nhan_vien_xac_nhan_id, phuong_thuc_id, so_tien, cong_thanh_toan, ma_giao_dich, thoi_gian_coc, trang_thai, ghi_chu)
SELECT CONCAT('PC-LS-', LPAD(b.k, 5, '0')), d.id, (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV002'), pt.id,
       GREATEST(ROUND(d.tong_tien_du_kien * 0.3, -4), 100000), 'MANUAL', CONCAT('COC', LPAD(d.id, 8, '0')),
       DATE_ADD(d.ngay_dat, INTERVAL 40 MINUTE), 'DA_THANH_TOAN', 'Cọc 30% khi đặt phòng'
FROM _ls_bk b JOIN dat_phong d ON d.id = b.dp_id JOIN phuong_thuc_thanh_toan pt ON pt.ma_phuong_thuc = IF(b.pt = 'TIEN_MAT', 'CHUYEN_KHOAN', b.pt)
WHERE b.st IN ('DA_HUY', 'NO_SHOW');

INSERT IGNORE INTO yeu_cau_huy_dat_phong (ma_yeu_cau, dat_phong_id, khach_hang_id, ly_do, thoi_gian_yeu_cau, so_tien_hoan_du_kien, trang_thai,
                                         nhan_vien_xu_ly_id, thoi_gian_xu_ly, so_tien_hoan_duyet, ghi_chu_xu_ly)
SELECT CONCAT('YCH-LS-', LPAD(b.k, 5, '0')), d.id, d.khach_hang_id,
       ELT(1 + b.k % 4, 'Thay đổi lịch công tác', 'Gia đình có việc đột xuất', 'Chuyến bay bị hủy', 'Đổi kế hoạch du lịch'),
       DATE_SUB(d.du_kien_nhan, INTERVAL 1 + b.k % 5 DAY), c.so_tien * IF(1 + b.k % 5 >= 3, 1, 0.5), 'DA_DUYET',
       (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV003'), DATE_ADD(DATE_SUB(d.du_kien_nhan, INTERVAL 1 + b.k % 5 DAY), INTERVAL 2 HOUR),
       c.so_tien * IF(1 + b.k % 5 >= 3, 1, 0.5), IF(1 + b.k % 5 >= 3, 'Hủy trước 3 ngày – hoàn 100% cọc', 'Hủy sát ngày – hoàn 50% cọc')
FROM _ls_bk b JOIN dat_phong d ON d.id = b.dp_id JOIN phieu_coc c ON c.ma_phieu_coc = CONCAT('PC-LS-', LPAD(b.k, 5, '0'))
WHERE b.st = 'DA_HUY';

INSERT IGNORE INTO phieu_hoan_tien (ma_phieu_hoan, phieu_coc_id, yeu_cau_huy_id, nhan_vien_id, phuong_thuc_id, so_tien, ly_do, thoi_gian_hoan, ma_giao_dich, trang_thai)
SELECT CONCAT('HT-LS-', LPAD(b.k, 5, '0')), c.id, y.id, y.nhan_vien_xu_ly_id, c.phuong_thuc_id, y.so_tien_hoan_duyet,
       'Hoàn cọc do hủy đặt phòng', DATE_ADD(y.thoi_gian_xu_ly, INTERVAL 1 HOUR), CONCAT('HOAN', LPAD(c.id, 8, '0')), 'THANH_CONG'
FROM _ls_bk b
JOIN phieu_coc c ON c.ma_phieu_coc = CONCAT('PC-LS-', LPAD(b.k, 5, '0'))
JOIN yeu_cau_huy_dat_phong y ON y.ma_yeu_cau = CONCAT('YCH-LS-', LPAD(b.k, 5, '0'))
WHERE b.st = 'DA_HUY' AND y.so_tien_hoan_duyet > 0;

-- 8. Dịch vụ: lần sử dụng + 1 hóa đơn dịch vụ / booking + thanh toán. Booking dùng khuyến mãi được tặng buffet sáng (0đ).
INSERT INTO _ls_sv (k, n, dv, qty, day_idx, hour_vn)
SELECT b.k, 99, 'AN_SANG', (SELECT SUM(LEAST(r.adults, 4)) FROM _ls_bkr r WHERE r.k = b.k) * b.nights, 0, 7
FROM _ls_bk b WHERE b.km_id IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM _ls_sv s WHERE s.k = b.k AND s.n = 99);
DELETE FROM _ls_sv WHERE dv = 'AN_SANG' AND n <> 99 AND k IN (SELECT k FROM _ls_bk WHERE km_id IS NOT NULL);

INSERT IGNORE INTO su_dung_dich_vu (ma_su_dung, dat_phong_id, phong_id, dich_vu_id, thoi_gian_yeu_cau, thoi_gian_phuc_vu, so_luong, don_gia, thanh_tien,
                                   trang_thai, ghi_chu, qua_tang_khuyen_mai_id, so_luong_mien_phi, tien_mien_phi)
SELECT CONCAT('SD-LS-', LPAD(s.k, 5, '0'), '-', s.n), b.dp_id,
       (SELECT MIN(r.phong_id) FROM _ls_bkr r WHERE r.k = s.k), dv.id,
       TIMESTAMP(DATE_ADD(b.ngay_nhan, INTERVAL s.day_idx + IF(s.hour_vn < 14, 1, 0) DAY), MAKETIME(s.hour_vn - 7, 0, 0)),
       TIMESTAMP(DATE_ADD(b.ngay_nhan, INTERVAL s.day_idx + IF(s.hour_vn < 14, 1, 0) DAY), MAKETIME(s.hour_vn - 7, 30, 0)),
       s.qty, dv.don_gia, IF(s.n = 99, 0, s.qty * dv.don_gia), 'HOAN_THANH',
       IF(s.n = 99, 'Quà tặng khuyến mãi', NULL), IF(s.n = 99, q.id, NULL), IF(s.n = 99, s.qty, 0), IF(s.n = 99, s.qty * dv.don_gia, 0)
FROM _ls_sv s
JOIN _ls_bk b ON b.k = s.k
JOIN dich_vu dv ON dv.ma_dich_vu = s.dv
LEFT JOIN qua_tang_khuyen_mai q ON q.chinh_sach_gia_id = b.km_id AND q.dich_vu_id = dv.id
WHERE b.st = 'DA_TRA' AND b.dp_id IS NOT NULL;

INSERT IGNORE INTO hoa_don_dich_vu (ma_hoa_don, dat_phong_id, nhan_vien_lap_id, ngay_lap, tong_tien, trang_thai)
SELECT CONCAT('HDV-LS-', LPAD(b.k, 5, '0')), b.dp_id, nv.id,
       TIMESTAMP(DATE_ADD(b.ngay_nhan, INTERVAL b.nights DAY), MAKETIME(4, 10 + b.k % 20, 0)),
       (SELECT SUM(u.thanh_tien) FROM su_dung_dich_vu u WHERE u.dat_phong_id = b.dp_id), 'DA_THANH_TOAN'
FROM _ls_bk b JOIN nhan_vien nv ON nv.ma_nhan_vien = IF(b.k % 5 < 3, 'NV005', 'NV002')
WHERE b.st = 'DA_TRA' AND EXISTS (SELECT 1 FROM su_dung_dich_vu u WHERE u.dat_phong_id = b.dp_id);

INSERT IGNORE INTO chi_tiet_hoa_don_dich_vu (hoa_don_dich_vu_id, su_dung_dich_vu_id, thanh_tien)
SELECT h.id, u.id, u.thanh_tien
FROM hoa_don_dich_vu h JOIN su_dung_dich_vu u ON u.dat_phong_id = h.dat_phong_id
WHERE h.ma_hoa_don LIKE 'HDV-LS-%';

INSERT IGNORE INTO thanh_toan_dich_vu (ma_thanh_toan, hoa_don_dich_vu_id, nhan_vien_thu_id, phuong_thuc_id, so_tien, thoi_gian_thanh_toan, ma_giao_dich, trang_thai)
SELECT CONCAT('TT-', h.ma_hoa_don), h.id, h.nhan_vien_lap_id, pt.id, h.tong_tien, DATE_ADD(h.ngay_lap, INTERVAL 2 MINUTE),
       IF(b.pt = 'TIEN_MAT', NULL, CONCAT('GDV', LPAD(h.id, 8, '0'))), 'THANH_CONG'
FROM hoa_don_dich_vu h
JOIN _ls_bk b ON h.ma_hoa_don = CONCAT('HDV-LS-', LPAD(b.k, 5, '0'))
JOIN phuong_thuc_thanh_toan pt ON pt.ma_phuong_thuc = b.pt
WHERE h.tong_tien > 0;

-- 9. Đánh giá của khách + phản hồi của khách sạn ------------------------------------------------------------------
CREATE TABLE _ls_rv ENGINE = InnoDB AS
{REVIEWS};
INSERT IGNORE INTO danh_gia (ma_danh_gia, dat_phong_id, khach_hang_id, diem_tong, diem_phong, diem_dich_vu, noi_dung, ngay_danh_gia, trang_thai,
                            phan_hoi_khach_san, nhan_vien_phan_hoi_id, ngay_phan_hoi)
SELECT CONCAT('DG-LS-', LPAD(b.k, 5, '0')), d.id, d.khach_hang_id, b.rv, b.rv_room, b.rv_svc, t.noi_dung,
       LEAST(DATE_ADD(d.du_kien_tra, INTERVAL 6 + b.k % 40 HOUR), UTC_TIMESTAMP()), 'HIEN_THI',
       IF(b.rv_reply = 1, t.phan_hoi, NULL), IF(b.rv_reply = 1, (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV003'), NULL),
       IF(b.rv_reply = 1, LEAST(DATE_ADD(d.du_kien_tra, INTERVAL 30 + b.k % 40 HOUR), UTC_TIMESTAMP()), NULL)
FROM _ls_bk b JOIN dat_phong d ON d.id = b.dp_id JOIN _ls_rv t ON t.diem = b.rv AND t.stt = b.rv_text
WHERE b.st = 'DA_TRA' AND b.rv > 0;

-- 10. Phiếu nhập hàng hằng tháng (theo số đêm phòng đã bán trong tháng) – chi phí cho báo cáo Doanh thu ----------------
--     Chỉ tạo phiếu + chi tiết (đã xác nhận), không tạo lô / giao dịch kho nên KHÔNG làm thay đổi tồn kho hiện tại.
DROP TABLE IF EXISTS _ls_num;
CREATE TABLE _ls_num (n INT PRIMARY KEY) ENGINE = InnoDB;
INSERT INTO _ls_num VALUES PLACEHOLDER_NUM36;
DROP TABLE IF EXISTS _ls_pn;
CREATE TABLE _ls_pn ENGINE = InnoDB AS
SELECT m.n, DATE_ADD(@ls_base, INTERVAL m.n MONTH) AS thang,
       (SELECT COUNT(*) FROM gia_dem_dat_phong g
         WHERE g.ngay_luu_tru >= DATE_ADD(@ls_base, INTERVAL m.n MONTH) AND g.ngay_luu_tru < DATE_ADD(@ls_base, INTERVAL m.n + 1 MONTH)) AS dem
FROM _ls_num m
WHERE DATE_ADD(@ls_base, INTERVAL m.n + 1 MONTH) <= DATE_FORMAT(@ls_today, '%Y-%m-01');
DROP TABLE IF EXISTS _ls_pn_line;
CREATE TABLE _ls_pn_line ENGINE = InnoDB AS
SELECT p.n, p.thang, x.ncc, x.hang, GREATEST(1, ROUND(p.dem * x.dinh_muc + x.co_dinh, 0)) AS so_luong, h.id AS hang_id,
       ROUND(h.gia_von_tham_chieu * (1 - 0.03 * FLOOR(TIMESTAMPDIFF(MONTH, p.thang, @ls_today) / 12)), -2) AS don_gia
FROM _ls_pn p
JOIN (SELECT 'NCC_NUOC' AS ncc, 'NUOC_SUOI' AS hang, 2.0 AS dinh_muc, 0 AS co_dinh
      UNION ALL SELECT 'NCC_NUOC', 'BIA_LON', 0.35, 0
      UNION ALL SELECT 'NCC_NUOC', 'CA_PHE_GOI', 2.0, 0
      UNION ALL SELECT 'NCC_VATTU', 'DAU_GOI', 2.0, 0
      UNION ALL SELECT 'NCC_VATTU', 'BAN_CHAI', 1.6, 0
      UNION ALL SELECT 'NCC_VATTU', 'GIAY_VS', 0.6, 0
      UNION ALL SELECT 'NCC_VATTU', 'KHAN_TAM', 0.03, 8) x
JOIN danh_muc_hang_hoa h ON h.ma_hang = x.hang
WHERE p.dem > 0
UNION ALL
-- Đầu mỗi năm mua thêm tài sản thay mới (máy sấy tóc, tivi)
SELECT p.n, p.thang, 'NCC_VATTU', h.ma_hang, IF(h.ma_hang = 'TV_43', 3, 6), h.id, h.gia_von_tham_chieu
FROM _ls_pn p JOIN danh_muc_hang_hoa h ON h.ma_hang IN ('MAY_SAY', 'TV_43')
WHERE MONTH(p.thang) = 3;

INSERT IGNORE INTO phieu_nhap (ma_phieu_nhap, nha_cung_cap_id, kho_id, nhan_vien_tao_id, nhan_vien_xac_nhan_id, ngay_nhap, xac_nhan_luc,
                               so_hoa_don_ncc, ngay_hoa_don_ncc, tong_tien_hang, chiet_khau, tien_thue, tong_thanh_toan, trang_thai, ghi_chu, created_at, updated_at)
SELECT CONCAT('LS-PN-', DATE_FORMAT(l.thang, '%Y%m'), '-', ncc.ma_nha_cung_cap), ncc.id,
       (SELECT id FROM kho WHERE ma_kho = 'KHO_CHINH'), (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV006'),
       (SELECT id FROM nhan_vien WHERE ma_nhan_vien = 'NV003'),
       TIMESTAMP(DATE_ADD(l.thang, INTERVAL IF(ncc.ma_nha_cung_cap = 'NCC_NUOC', 2, 5) DAY), '02:00:00'),
       TIMESTAMP(DATE_ADD(l.thang, INTERVAL IF(ncc.ma_nha_cung_cap = 'NCC_NUOC', 2, 5) DAY), '04:00:00'),
       CONCAT('HĐ', DATE_FORMAT(l.thang, '%y%m'), LPAD(ncc.id, 3, '0')), DATE_ADD(l.thang, INTERVAL IF(ncc.ma_nha_cung_cap = 'NCC_NUOC', 2, 5) DAY),
       SUM(l.so_luong * l.don_gia), 0, ROUND(SUM(l.so_luong * l.don_gia) * 0.08, 0), ROUND(SUM(l.so_luong * l.don_gia) * 1.08, 0),
       'DA_XAC_NHAN', CONCAT('Nhập hàng định kỳ tháng ', DATE_FORMAT(l.thang, '%m/%Y')),
       TIMESTAMP(DATE_ADD(l.thang, INTERVAL IF(ncc.ma_nha_cung_cap = 'NCC_NUOC', 2, 5) DAY), '02:00:00'),
       TIMESTAMP(DATE_ADD(l.thang, INTERVAL IF(ncc.ma_nha_cung_cap = 'NCC_NUOC', 2, 5) DAY), '04:00:00')
FROM _ls_pn_line l JOIN nha_cung_cap ncc ON ncc.ma_nha_cung_cap = l.ncc
GROUP BY l.thang, ncc.id, ncc.ma_nha_cung_cap;

INSERT INTO chi_tiet_phieu_nhap (phieu_nhap_id, danh_muc_hang_hoa_id, so_luong, don_gia_nhap, thanh_tien)
SELECT pn.id, l.hang_id, l.so_luong, l.don_gia, l.so_luong * l.don_gia
FROM _ls_pn_line l
JOIN phieu_nhap pn ON pn.ma_phieu_nhap = CONCAT('LS-PN-', DATE_FORMAT(l.thang, '%Y%m'), '-', l.ncc)
WHERE NOT EXISTS (SELECT 1 FROM chi_tiet_phieu_nhap c WHERE c.phieu_nhap_id = pn.id AND c.danh_muc_hang_hoa_id = l.hang_id);

-- Dọn bảng tạm -------------------------------------------------------------------------------------------------------
DROP TABLE IF EXISTS _ls_kh, _ls_bk, _ls_bkr, _ls_sv, _ls_night, _ls_num, _ls_rv, _ls_km, _ls_trung, _ls_pn, _ls_pn_line;
SET SQL_SAFE_UPDATES = 1;

-- ------------------------------------------------------------
-- XÓA DỮ LIỆU LỊCH SỬ (nếu cần): bỏ comment, chạy theo thứ tự
-- DELETE FROM danh_gia WHERE ma_danh_gia LIKE 'DG-LS-%';
-- DELETE FROM thanh_toan_dich_vu WHERE ma_thanh_toan LIKE 'TT-HDV-LS-%';
-- DELETE FROM hoa_don_dich_vu WHERE ma_hoa_don LIKE 'HDV-LS-%';
-- DELETE FROM su_dung_dich_vu WHERE ma_su_dung LIKE 'SD-LS-%';
-- DELETE FROM thanh_toan_hoa_don_phong WHERE ma_thanh_toan LIKE 'TT-HD-LS-%';
-- DELETE FROM hoa_don_phong WHERE ma_hoa_don LIKE 'HD-LS-%';
-- DELETE FROM phieu_hoan_tien WHERE ma_phieu_hoan LIKE 'HT-LS-%';
-- DELETE FROM yeu_cau_huy_dat_phong WHERE ma_yeu_cau LIKE 'YCH-LS-%';
-- DELETE FROM phieu_coc WHERE ma_phieu_coc LIKE 'PC-LS-%';
-- DELETE FROM dat_phong WHERE ma_dat_phong LIKE 'LS-%';
-- DELETE FROM phieu_nhap WHERE ma_phieu_nhap LIKE 'LS-PN-%';
-- DELETE FROM khach_hang WHERE ma_khach_hang LIKE 'KHLS%' AND NOT EXISTS (SELECT 1 FROM dat_phong d WHERE d.khach_hang_id = khach_hang.id);
"""

if __name__ == "__main__":
    main()
