namespace JourCensored.Video;

/// <summary>
/// Oyun ekranı tamamen kaplayınca Windows (DWM) o ekranı "doğrudan" gösterir ve masaüstünü yeniden
/// çizmeyi bırakır. Ekran/pencere yakalama DWM'nin çizdiği kareleri aldığı için kareler seyrekleşir;
/// fare hareketi DWM'yi uyandırınca düzelir (kullanıcıda 180 Hz monitörde görüldü). Bu sınıf her
/// monitörün köşesine görünmez, tıklanmaz, 1 piksellik bir pencere koyup saniyede ~60 kez değiştirir:
/// DWM fare hareket ediyormuş gibi sürekli çizer.
/// </summary>
internal sealed class CompositionKeepAlive : IDisposable
{
    private readonly List<Dot> _dots = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    private bool _phase;

    /// <summary>Arayüz iş parçacığından çağrılmalı.</summary>
    public CompositionKeepAlive()
    {
        foreach (var s in Screen.AllScreens)
        {
            var d = new Dot(s.Bounds.Location);
            d.Show();
            _dots.Add(d);
        }
        _timer.Tick += (_, _) =>
        {
            _phase = !_phase;
            foreach (var d in _dots) d.Flip(_phase);
        };
        _timer.Start();
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Dispose();
        foreach (var d in _dots)
        {
            d.AllowClose = true;
            d.Close();
            d.Dispose();
        }
        _dots.Clear();
    }

    private sealed class Dot : Form
    {
        private readonly Point _at;
        public bool AllowClose { get; set; }

        public Dot(Point at)
        {
            _at = at;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Color.Black;
            Opacity = 0.02; // neredeyse görünmez; tamamen saydam olsa DWM çizmeyi atlayabilir
            Text = "";
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // Katmanlı, tıklamayı geçiren, görev çubuğunda/Alt+Tab'da görünmeyen, odak almayan, en üstte.
                cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000 | 0x8;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            const uint NoActivate = 0x0010;
            SetWindowPos(Handle, new IntPtr(-1) /* HWND_TOPMOST */, _at.X, _at.Y, 1, 1, NoActivate);
        }

        public void Flip(bool phase)
        {
            if (IsDisposed) return;
            // İçerik değişmeli: aynı kalırsa DWM yeniden çizmez.
            BackColor = phase ? Color.FromArgb(0, 0, 0) : Color.FromArgb(1, 1, 1);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!AllowClose && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    }
}
