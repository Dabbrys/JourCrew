using System.Runtime.InteropServices;

namespace JourCensored.Video;

/// <summary>
/// Live Studio'nun yakaladığı pencere. Simge durumuna küçültülemez (küçültülen pencere
/// yakalanamaz) ve sansür çalışırken kapatılamaz.
/// </summary>
internal sealed class VideoWindow : Form
{
    private readonly Action<string> _log;
    public bool AllowClose { get; set; }
    public bool Hidden { get; private set; }
    private Point _visibleLocation;

    public Point VisibleLocation => Hidden ? _visibleLocation : Location;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        base.OnHandleDestroyed(e);
    }

    /// <summary>Monitör eklenir/çıkarılırsa gizli pencere görünür alana düşebilir: yeniden dışarı taşı.</summary>
    private void OnDisplayChanged(object? sender, EventArgs e)
    {
        if (!Hidden || IsDisposed) return;
        // Olay başka iş parçacığından gelir; pencere bu arada kapanmış olabilir.
        try { BeginInvoke(MoveToHiddenSpot); } catch (InvalidOperationException) { }
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    /// <summary>
    /// En sağdaki monitörde 1 piksel kalacak şekilde dışarı taşı ve bütün pencerelerin arkasına gönder.
    /// Tamamen ekran dışındaki pencereyi Windows monitör hızında çizmiyor (yayında fps düşüyordu).
    /// </summary>
    private void MoveToHiddenSpot()
    {
        if (IsDisposed) return;
        var mons = Screen.AllScreens.Select(sc => (sc.Bounds.Left, sc.Bounds.Top, sc.Bounds.Right, sc.Bounds.Bottom)).ToList();
        var (x, y) = WindowPlacement.Peek(mons);
        const uint NoSize = 0x0001, NoActivate = 0x0010;
        SetWindowPos(Handle, new IntPtr(1) /* HWND_BOTTOM */, x, y, 0, 0, NoSize | NoActivate);
    }

    /// <summary>
    /// Gizle: pencere bütün monitörlerin dışına taşınır ama açık kalır (küçültülen pencere
    /// yakalanamaz). Göster: gizlenmeden önceki konuma döner.
    /// </summary>
    public void SetHidden(bool hidden)
    {
        if (hidden == Hidden) return;
        if (hidden)
        {
            _visibleLocation = Location;
            MoveToHiddenSpot();
        }
        else
        {
            var target = _visibleLocation;
            // Monitör düzeni değiştiyse görünür bir yere getir.
            if (!Screen.AllScreens.Any(sc => sc.WorkingArea.Contains(target.X + 50, target.Y + 50)))
                target = Screen.PrimaryScreen!.WorkingArea.Location;
            Location = target;
            Activate();
        }
        Hidden = hidden;
    }

    public VideoWindow(int width, int height, int? x, int? y, Action<string> log)
    {
        _log = log;
        Text = DelayedVideo.WindowTitle;
        if (JourCensored.UI.Theme.AppIcon(32) is { } icon) Icon = icon;
        // Ekrandan büyükse en-boy oranı korunarak küçültülür (görüntü yine tam çözünürlükte
        // çizilir; pencere büyütüldükçe Live Studio daha net yakalar).
        var screen = x is int sx && y is int sy ? Screen.FromPoint(new Point(sx, sy)) : Screen.PrimaryScreen!;
        var (cw, ch) = WindowFit.Fit(width, height, screen.WorkingArea.Width, screen.WorkingArea.Height, 0.9);
        ClientSize = new System.Drawing.Size(cw, ch);
        MinimizeBox = false;
        BackColor = System.Drawing.Color.Black;
        ShowInTaskbar = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
        if (x is int px && y is int py && Screen.AllScreens.Any(s => s.WorkingArea.Contains(px + 50, py + 50)))
        {
            StartPosition = FormStartPosition.Manual;
            Location = new Point(px, py);
        }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        // Win+D vb. ile küçültülen pencere yakalanamaz: geri aç.
        if (WindowState == FormWindowState.Minimized && !AllowClose)
        {
            BeginInvoke(() => WindowState = FormWindowState.Normal);
            _log("Yayın Görüntüsü simge durumuna küçültülemez (yayında görüntü kesilir); geri açıldı.");
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!AllowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            _log("Yayın Görüntüsü penceresi açık kalmalı. Kapatmak için ana pencerede Durdur'a basın.");
        }
        base.OnFormClosing(e);
    }
}
