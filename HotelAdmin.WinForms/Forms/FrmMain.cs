using System.Globalization;
using HotelAdmin.Controls;
using HotelAdmin.Navigation;
using HotelAdmin.Pages;
using HotelAdmin.Services;
using HotelAdmin.Theme;

namespace HotelAdmin.Forms;

/// <summary>
/// Khung chính của app: sidebar (menu theo vai trò) + header (tiêu đề, tìm kiếm, thông báo, người dùng)
/// + vùng nội dung nạp các trang (UserControl kế thừa PageBase).
/// </summary>
public sealed class FrmMain : Form
{
    private static readonly CultureInfo Vi = new("vi-VN");

    private readonly ApiClient api;
    private readonly UserSession session;
    private readonly AppConfig config;

    private readonly Panel sidebar = new();
    private readonly FlowLayoutPanel menu = new();
    private readonly Panel header = new();
    private readonly Panel content = new();
    private readonly Label lblTitle = new();
    private readonly Label lblSubtitle = new();
    private readonly List<SidebarButton> menuButtons = [];

    // Từ khóa phụ (không dấu, chữ thường) để ô "Tìm chức năng" mở đúng màn hình khi người dùng không gõ đúng tên menu.
    private static readonly Dictionary<string, string> ModuleKeywords = new()
    {
        [Modules.Dashboard] = "tong quan,trang chu,dashboard,cong suat",
        ["bookings"] = "booking,dat phong,giu cho,coc,huy phong,no-show",
        ["frontdesk"] = "check-in,checkin,check-out,checkout,nhan phong,tra phong,le tan,gia han",
        ["rooms"] = "phong,so do phong,trang thai phong",
        ["housekeeping"] = "don phong,buong phong,su co,ve sinh,can don",
        ["services"] = "dich vu,an sang,giat ui,dua don,minibar",
        ["billing"] = "hoa don,thanh toan,phieu thu,hoan tien,vietqr,qr,cong no",
        ["promotions"] = "khuyen mai,voucher,uu dai,don nhom,qua tang,dot",
        ["pricing"] = "gia phong,gia mua,phu thu,tet,cuoi tuan,bang gia",
        ["customers"] = "khach hang,khach doan,hop dong,sdt,so dien thoai",
        ["inventory"] = "kho,tai san,nhap hang,vat tu,ton kho",
        ["staff"] = "nhan vien,phan quyen,tai khoan,vai tro,ca lam",
        ["reports"] = "bao cao,doanh thu,thong ke,excel,bieu do,chi",
    };

    private PageBase? currentPage;
    private bool sessionExpiredHandled;

    public FrmMain(ApiClient api, UserSession session, AppConfig config)
    {
        this.api = api;
        this.session = session;
        this.config = config;

        Text = $"{config.HotelName} — App quản lý";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1480, 920);
        MinimumSize = new Size(1200, 720);
        WindowState = FormWindowState.Maximized;
        BackColor = AppTheme.Background;
        Font = AppTheme.Body;
        DoubleBuffered = true;

        BuildSidebar();
        BuildHeader();
        content.Dock = DockStyle.Fill;
        content.BackColor = AppTheme.Background;

        // Thứ tự add: Fill trước, sau đó Top, cuối cùng Left (để sidebar chiếm toàn chiều cao).
        var main = new Panel { Dock = DockStyle.Fill, BackColor = AppTheme.Background };
        main.Controls.Add(content);
        main.Controls.Add(header);
        Controls.Add(main);
        Controls.Add(sidebar);

        api.SessionExpired += OnSessionExpired;
        // Không để ô tìm kiếm ở header tự nhận focus khi mở app (focus làm ẩn chữ gợi ý, ô trông trống trơn).
        Shown += async (_, _) => { ActiveControl = null; await NavigateAsync(Modules.Dashboard); };
    }

    /// <summary>true khi người dùng bấm Đăng xuất (Program sẽ mở lại màn hình đăng nhập).</summary>
    public bool LogoutRequested { get; private set; }

    // ======================================================================
    // Sidebar
    // ======================================================================
    private void BuildSidebar()
    {
        sidebar.Dock = DockStyle.Left;
        sidebar.Width = 250;
        sidebar.BackColor = AppTheme.Surface;
        sidebar.Padding = new Padding(18, 0, 18, 18);
        sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(AppTheme.Border);
            e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };

        var logo = new LogoMark { Text = config.HotelName, Dock = DockStyle.Top, Height = 84 };

        menu.Dock = DockStyle.Fill;
        menu.FlowDirection = FlowDirection.TopDown;
        menu.WrapContents = false;
        menu.AutoScroll = true;
        menu.BackColor = AppTheme.Surface;
        menu.Padding = new Padding(0, 0, 0, 8);

        string? lastGroup = null;
        foreach (var module in Modules.All.Where(m => m.Roles.Length == 0 || session.HasAnyRole(m.Roles)))
        {
            if (module.Group != lastGroup)
            {
                menu.Controls.Add(new Label
                {
                    Text = module.Group,
                    Font = AppTheme.SmallBold,
                    ForeColor = AppTheme.TextMuted,
                    AutoSize = false,
                    Size = new Size(210, 30),
                    TextAlign = ContentAlignment.BottomLeft,
                    Margin = new Padding(4, lastGroup is null ? 0 : 10, 0, 4)
                });
                lastGroup = module.Group;
            }

            var button = new SidebarButton(module.Glyph, module.Text)
            {
                PageKey = module.Key,
                Width = 212,
                Margin = new Padding(0, 0, 0, 2)
            };
            button.Click += async (_, _) => await NavigateAsync(module.Key);
            menuButtons.Add(button);
            menu.Controls.Add(button);
        }

        var sessionCard = BuildSessionCard();
        sidebar.Controls.Add(menu);
        sidebar.Controls.Add(sessionCard);
        sidebar.Controls.Add(logo);
    }

    /// <summary>Card cuối sidebar: thông tin vai trò + nút đăng xuất (thay khối quảng cáo của mẫu).</summary>
    private Control BuildSessionCard()
    {
        var card = new RoundedPanel
        {
            Dock = DockStyle.Bottom,
            Height = 150,
            FillColor = AppTheme.Mint,
            BorderColor = Color.Transparent,
            Padding = new Padding(16)
        };
        var role = new Label
        {
            Text = session.RoleTitle,
            Font = AppTheme.BodyBold,
            ForeColor = AppTheme.Forest,
            AutoSize = false,
            AutoEllipsis = true,
            Location = new Point(16, 16),
            Size = new Size(180, 22),
            BackColor = Color.Transparent
        };
        var perms = new Label
        {
            Text = $"{session.Me.Permissions.Count} quyền · mã NV {session.Me.StaffCode ?? "-"}",
            Font = AppTheme.Small,
            ForeColor = AppTheme.TextSoft,
            AutoSize = false,
            Location = new Point(16, 40),
            Size = new Size(180, 40),
            BackColor = Color.Transparent
        };
        var logout = new FlatButton
        {
            Text = "Đăng xuất",
            IconGlyph = Glyph.Power,
            FillColor = AppTheme.Lime,
            Location = new Point(16, 92),
            Size = new Size(150, 40)
        };
        logout.Click += (_, _) => Logout();
        card.Controls.AddRange([role, perms, logout]);
        return card;
    }

    // ======================================================================
    // Header
    // ======================================================================
    private void BuildHeader()
    {
        header.Dock = DockStyle.Top;
        header.Height = 92;
        header.BackColor = AppTheme.Background;
        header.Padding = new Padding(24, 18, 24, 10);

        lblTitle.Font = AppTheme.PageTitle;
        lblTitle.ForeColor = AppTheme.Text;
        lblTitle.AutoSize = true;
        lblTitle.Location = new Point(24, 14);

        lblSubtitle.Font = AppTheme.Small;
        lblSubtitle.ForeColor = AppTheme.TextMuted;
        lblSubtitle.AutoSize = true;
        lblSubtitle.Location = new Point(27, 56);

        // Cụm bên phải: tìm module · làm mới · thông báo · người dùng
        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = AppTheme.Background,
            Padding = new Padding(0, 4, 0, 0)
        };

        var search = new RoundedTextBox(Glyph.Search) { Width = 280, Height = 42, PlaceholderText = "Tìm chức năng (vd: hóa đơn, kho)...", Margin = new Padding(0, 0, 14, 0) };
        // Ô tìm CHỨC NĂNG (không tìm dữ liệu): gõ tên hoặc từ khóa của màn hình rồi Enter để mở.
        // 05/12: không phân biệt dấu ("hoa don" = "Hóa đơn"), có từ khóa phụ ("voucher" → Khuyến mãi),
        // gợi ý khi gõ, báo khi không tìm thấy; chỉ tìm trong các chức năng tài khoản được phép dùng.
        var searchTip = new ToolTip();
        searchTip.SetToolTip(search.Inner, "Gõ tên chức năng rồi Enter để mở nhanh (vd: hoa don, voucher, check-in)");
        search.Inner.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
        search.Inner.AutoCompleteSource = AutoCompleteSource.CustomSource;
        search.Inner.AutoCompleteCustomSource.AddRange(menuButtons.Select(b => b.Text).ToArray());
        search.Inner.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { search.Text = ""; e.SuppressKeyPress = true; return; }
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            var q = DataView.Fold(search.Text).Trim();
            if (q.Length == 0) return;
            var match = menuButtons.FirstOrDefault(b => DataView.Fold(b.Text).Contains(q, StringComparison.Ordinal))
                ?? menuButtons.FirstOrDefault(b => ModuleKeywords.TryGetValue(b.PageKey, out var k)
                    && k.Split(',').Any(w => w.Contains(q, StringComparison.Ordinal)));
            if (match is null)
            {
                searchTip.Show($"Không có chức năng \"{search.Text.Trim()}\" trong menu của bạn.", search.Inner, 0, search.Inner.Height + 6, 2500);
                return;
            }
            search.Text = "";
            await NavigateAsync(match.PageKey);
        };

        var refresh = HeaderIcon(Glyph.Refresh, "Làm mới dữ liệu");
        refresh.Click += async (_, _) => await ReloadCurrentAsync();

        // Chuông thông báo: hiện số chưa đọc, tự kiểm tra mỗi 30 giây; có thông báo mới thì hiện popup góc màn hình.
        var bell = HeaderIcon(Glyph.Bell, "Thông báo nội bộ");
        bell.ShowDot = false;
        long? lastSeenId = null;          // id thông báo mới nhất đã biết (null = chưa kiểm tra lần nào)
        var bellBusy = false;
        var inboxOpen = false;
        HotelAdmin.Controls.NotificationToast? toast = null;

        async Task OpenInboxAsync()
        {
            if (inboxOpen) return;
            inboxOpen = true;
            toast?.Close();
            try
            {
                using var dialog = new Dialogs.NotificationsDialog(api, session);
                dialog.ShowDialog(this);
            }
            finally { inboxOpen = false; }
            await UpdateBellAsync(false);
        }

        async Task ShowToastAsync(int unread)
        {
            var items = Models.J.Items(await api.GetJsonAsync("v1/notifications?unreadOnly=true&pageSize=1"));
            if (items.Count == 0) return;
            var n = items[0];
            toast?.Close();
            toast = new HotelAdmin.Controls.NotificationToast(
                Models.J.Str(n, "notification.loai_thong_bao"), Models.J.Str(n, "notification.tieu_de"), Models.J.Str(n, "notification.noi_dung"),
                Models.J.Str(n, "notification.muc_do") == "QUAN_TRONG", Math.Max(0, unread - 1));
            toast.Opened += async (_, _) => await OpenInboxAsync();
            toast.FormClosed += (s, _) => { if (ReferenceEquals(toast, s)) toast = null; };
            toast.ShowNear(this);
        }

        async Task UpdateBellAsync(bool allowPopup)
        {
            if (bellBusy) return;
            bellBusy = true;
            try
            {
                var info = await api.GetJsonAsync("v1/notifications/unread-count");
                var count = (int)Models.J.Long(info, "count");
                var latest = Models.J.LongOrNull(info, "latest_id") ?? 0;
                bell.BadgeCount = count;
                bell.ShowDot = count > 0;
                bell.Invalidate();
                var isNew = lastSeenId is { } seen && latest > seen;
                if (lastSeenId is null || latest > lastSeenId) lastSeenId = latest;
                if (allowPopup && isNew && !inboxOpen) await ShowToastAsync(count);
            }
            catch (ApiException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                // API đang chạy là bản cũ chưa có /unread-count: dùng cách cũ, chỉ hiện chấm đỏ, không báo lỗi.
                try
                {
                    bell.BadgeCount = 0;
                    bell.ShowDot = Models.J.Items(await api.GetJsonAsync("v1/notifications?unreadOnly=true&pageSize=1")).Count > 0;
                    bell.Invalidate();
                }
                catch (Exception) { }
            }
            catch (Exception) { /* kiểm tra nền: không hiện hộp lỗi, lần sau thử lại */ }
            finally { bellBusy = false; }
        }

        var bellTimer = new System.Windows.Forms.Timer { Interval = 30_000 };
        bellTimer.Tick += async (_, _) => await UpdateBellAsync(true);
        Shown += async (_, _) => { await UpdateBellAsync(false); bellTimer.Start(); };
        FormClosed += (_, _) => { bellTimer.Stop(); bellTimer.Dispose(); toast?.Close(); };
        bell.Click += async (_, _) => await OpenInboxAsync();

        var avatar = new Avatar { Text = session.Initials, Size = new Size(42, 42), Margin = new Padding(12, 0, 8, 0) };
        var who = new Panel { Size = new Size(190, 44), BackColor = AppTheme.Background, Margin = new Padding(0) };
        who.Controls.Add(new Label { Text = session.DisplayName, Font = AppTheme.BodyBold, ForeColor = AppTheme.Text, AutoSize = false, AutoEllipsis = true, Location = new Point(0, 2), Size = new Size(190, 20) });
        who.Controls.Add(new Label { Text = session.RoleTitle, Font = AppTheme.Small, ForeColor = AppTheme.TextMuted, AutoSize = false, AutoEllipsis = true, Location = new Point(0, 23), Size = new Size(190, 18) });

        var userMenu = new ContextMenuStrip();
        userMenu.Items.Add($"Đăng nhập: {session.Me.Email ?? session.DisplayName}").Enabled = false;
        userMenu.Items.Add(new ToolStripSeparator());
        userMenu.Items.Add("Đăng xuất", null, (_, _) => Logout());
        avatar.Click += (_, _) => userMenu.Show(avatar, new Point(0, avatar.Height + 4));
        who.Click += (_, _) => userMenu.Show(who, new Point(0, who.Height + 4));
        avatar.Cursor = Cursors.Hand;

        right.Controls.AddRange([search, refresh, bell, avatar, who]);
        header.Controls.Add(lblTitle);
        header.Controls.Add(lblSubtitle);
        header.Controls.Add(right);
    }

    private static IconBox HeaderIcon(string glyph, string tooltip)
    {
        var icon = new IconBox(glyph)
        {
            Size = new Size(42, 42),
            Radius = 12,
            Margin = new Padding(0, 0, 10, 0),
            Cursor = Cursors.Hand,
            GlyphSize = 11f
        };
        new ToolTip().SetToolTip(icon, tooltip);
        return icon;
    }

    // ======================================================================
    // Điều hướng
    // ======================================================================
    private async Task NavigateAsync(string key)
    {
        var module = Modules.All.First(m => m.Key == key);
        foreach (var b in menuButtons) b.Selected = b.PageKey == key;

        // Map module -> trang. Module chưa làm vẫn dùng trang tạm (liệt kê chức năng + API còn thiếu).
        PageBase page = key switch
        {
            Modules.Dashboard => new DashboardPage(api, session),
            "rooms" => new RoomsPage(api, session),
            "bookings" => new BookingsPage(api, session),
            "frontdesk" => new FrontDeskPage(api, session),
            "billing" => new BillingPage(api, session),
            "housekeeping" => new HousekeepingPage(api, session),
            "services" => new ServicesPage(api, session),
            "customers" => new CustomersPage(api, session),
            "search" => new AdvancedSearchPage(api, session),
            "reports" => new ReportsPage(api, session),
            "pricing" => new PricingPage(api, session),
            "promotions" => new PromotionsPage(api, session),
            "staff" => new StaffPage(api, session),
            "inventory" => new InventoryPage(api, session),
            _ => new ModulePlaceholderPage(api, session, module)
        };

        content.SuspendLayout();
        var old = currentPage;
        currentPage = page;
        content.Controls.Add(page);
        if (old is not null)
        {
            content.Controls.Remove(old);
            old.Dispose();
        }
        content.ResumeLayout();

        lblTitle.Text = page.Title;
        await ReloadCurrentAsync();
    }

    private async Task ReloadCurrentAsync()
    {
        if (currentPage is null) return;
        var page = currentPage;
        lblSubtitle.Text = "Đang tải dữ liệu...";
        UseWaitCursor = true;
        try
        {
            await page.LoadDataAsync();
            if (page == currentPage) lblSubtitle.Text = SubtitleText();
        }
        catch (ApiException ex) when (!ex.IsUnauthorized)
        {
            lblSubtitle.Text = SubtitleText();
            MessageBox.Show(this, ex.Message, "Không tải được dữ liệu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (ApiException)
        {
            // 401 đã được xử lý qua sự kiện SessionExpired.
        }
        finally
        {
            UseWaitCursor = false;
        }
    }

    private static string SubtitleText()
    {
        var now = DateTime.Now;
        return $"{now.ToString("dddd, dd/MM/yyyy", Vi)} · cập nhật lúc {now:HH:mm}";
    }

    // ======================================================================
    // Phiên đăng nhập
    // ======================================================================
    private void OnSessionExpired(object? sender, EventArgs e)
    {
        if (sessionExpiredHandled || IsDisposed) return;
        sessionExpiredHandled = true;
        BeginInvoke(new Action(() =>
        {
            MessageBox.Show(this, "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.", "Hết phiên",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            LogoutRequested = true;
            Close();
        }));
    }

    private void Logout()
    {
        if (MessageBox.Show(this, "Bạn muốn đăng xuất?", "Đăng xuất", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        LogoutRequested = true;
        Close();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        api.SessionExpired -= OnSessionExpired;
        base.OnFormClosed(e);
    }
}
