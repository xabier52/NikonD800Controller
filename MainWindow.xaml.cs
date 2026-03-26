using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Nikon;

namespace NikonD800Controller
{
    public partial class MainWindow : Window
    {
        // ── SDK ──────────────────────────────────────────────────────────────
        private NikonManager _manager;
        private NikonDevice  _device;
        private bool         _liveViewActive = false;
        private int          _imageCounter   = 1;
        private string       _md3Path;

        // ── Timers (WPF usa DispatcherTimer) ─────────────────────────────────
        private DispatcherTimer _lvTimer;
        private DispatcherTimer _intervTimer;
        private DispatcherTimer _statusTimer;
        private DispatcherTimer _stackTimer;
        private DispatcherTimer _clockTimer;

        // ── Intervalómetro ────────────────────────────────────────────────────
        private int  _intervShootCount = 0;
        private int  _intervElapsed    = 0;
        private bool _intervRunning    = false;
        private bool _intervInDelay    = true;

        // ── Focus Stack ───────────────────────────────────────────────────────
        private bool _stackRunning = false;
        private int  _stackCount   = 0;

        // ── GPS ───────────────────────────────────────────────────────────────
        private double _gpsLat = 0, _gpsLon = 0;
        private bool   _gpsValid = false;

        // ── AE Lock ───────────────────────────────────────────────────────────
        private bool _aeLocked = false;

        // ── Histograma ────────────────────────────────────────────────────────
        private int[] _histR = new int[256];
        private int[] _histG = new int[256];
        private int[] _histB = new int[256];

        // ── Live View Zoom Window ─────────────────────────────────────────────
        private Window                              _lvZoomWindow = null;
        private System.Windows.Media.ScaleTransform _lvZoomScale  = null;

        // ── GDI interop (para convertir Bitmap → BitmapSource) ───────────────
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);

        // ════════════════════════════════════════════════════════════════════
        public MainWindow()
        {
            InitializeComponent();
            InitTimers();
            txtCopyright.Text = "© " + DateTime.Now.Year + " Verde Sin Filtro";
            PreloadDefaultValues();
            txtOutputFolder.Text = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                "Fotos_NikonD800");

            _md3Path = System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "Type0006.md3");

            if (!File.Exists(_md3Path))
            {
                Log("⚠ MD3 no encontrado: " + _md3Path);
                btnConnect.IsEnabled = false;
            }
            else
            {
                Log("✔ MD3 detectado OK");
            }
        }

        // ════════════════════════════════════════════════════════════════════
        //  VALORES POR DEFECTO — D800 completos de menor a mayor
        // ════════════════════════════════════════════════════════════════════
        private void PreloadDefaultValues()
        {
            // ── CÁMARA ───────────────────────────────────────────────────────

            // Apertura — f/1.2 a f/32 (de más abierto a más cerrado)
            PreloadCombo(cmbAperture, new[] {
                "f/1.2","f/1.4","f/1.6","f/1.8","f/2.0","f/2.2","f/2.5","f/2.8",
                "f/3.2","f/3.5","f/4.0","f/4.5","f/5.0","f/5.6","f/6.3","f/7.1",
                "f/8","f/9","f/10","f/11","f/13","f/14","f/16","f/18","f/20",
                "f/22","f/25","f/29","f/32" }, 7); // f/2.8 por defecto

            // Velocidad de obturación — de más lenta a más rápida
            PreloadCombo(cmbShutter, new[] {
                "Bulb","30s","25s","20s","15s","13s","10s","8s","6s",
                "5s","4s","3s","2.5s","2s","1.6s","1.3s","1s",
                "0.8s","0.6s","0.5s","0.4s","0.3s",
                "1/4","1/5","1/6","1/8","1/10","1/13","1/15","1/20","1/25",
                "1/30","1/40","1/50","1/60","1/80","1/100","1/125","1/160",
                "1/200","1/250","1/320","1/400","1/500","1/640","1/800",
                "1/1000","1/1250","1/1600","1/2000","1/2500","1/3200",
                "1/4000","1/5000","1/6400","1/8000" }, 37); // 1/125

            // ISO — de más bajo a más alto
            PreloadCombo(cmbIso, new[] {
                "Lo 1.0 (ISO 50)","Lo 0.7 (ISO 64)","Lo 0.3 (ISO 80)",
                "ISO 100","ISO 125","ISO 160","ISO 200","ISO 250","ISO 320",
                "ISO 400","ISO 500","ISO 640","ISO 800","ISO 1000","ISO 1250",
                "ISO 1600","ISO 2000","ISO 2500","ISO 3200","ISO 4000",
                "ISO 5000","ISO 6400","ISO 8000","ISO 10000","ISO 12800",
                "Hi 0.3 (ISO 16000)","Hi 0.7 (ISO 20000)",
                "Hi 1.0 (ISO 25600)","Hi 2.0 (ISO 51200)" }, 3); // ISO 100

            // Balance de blancos
            PreloadCombo(cmbWb, new[] {
                "Auto 1 (Mantener blancos)","Auto 2 (Mantener ambiente)",
                "Luz natural (5200K)","Nublado (6000K)","Sombra (8000K)",
                "Incandescente (3000K)","Fluorescente (4200K)",
                "Flash (5400K)","Preseleccion manual (PRE)",
                "Temperatura de color (2500-10000K)" }, 2); // Luz natural

            // ── EXPOSICIÓN ───────────────────────────────────────────────────

            // Compensación exposición — de -5 a +5 EV en pasos de 1/3
            PreloadCombo(cmbExpComp, new[] {
                "-5 EV","-4.7 EV","-4.3 EV","-4 EV","-3.7 EV","-3.3 EV",
                "-3 EV","-2.7 EV","-2.3 EV","-2 EV","-1.7 EV","-1.3 EV",
                "-1 EV","-0.7 EV","-0.3 EV","0 EV",
                "+0.3 EV","+0.7 EV","+1 EV","+1.3 EV","+1.7 EV","+2 EV",
                "+2.3 EV","+2.7 EV","+3 EV","+3.3 EV","+3.7 EV",
                "+4 EV","+4.3 EV","+4.7 EV","+5 EV" }, 15); // 0 EV

            // Bracketing AEB — paso de menor a mayor
            PreloadCombo(cmbAEB, new[] {
                "0.3 EV (1/3 paso)","0.7 EV (2/3 paso)",
                "1.0 EV (1 paso)","1.3 EV","1.7 EV",
                "2.0 EV (2 pasos)","2.3 EV","2.7 EV",
                "3.0 EV (3 pasos)" }, 2); // 1 EV

            // Active D-Lighting — de desactivado a máximo
            PreloadCombo(cmbADL, new[] {
                "Off (Desactivado)","Low (Bajo)","Normal",
                "High (Alto)","Extra High (Extra alto)","Auto" }, 0);

            // ── FOCO ─────────────────────────────────────────────────────────

            // Modo AF
            PreloadCombo(cmbAFMode, new[] {
                "AF-S  Single-servo (estático)","AF-C  Continuous-servo (movimiento)",
                "AF-A  Auto-servo (auto)","MF  Manual focus" }, 0);

            // Zona AF — de más precisa a más automática
            PreloadCombo(cmbAFArea, new[] {
                "Single point AF (1 punto)","Dynamic area AF 9 puntos",
                "Dynamic area AF 21 puntos","Dynamic area AF 51 puntos",
                "3D tracking (51 puntos)","Group area AF",
                "Auto area AF (automático)" }, 0);

            // ── FLASH ─────────────────────────────────────────────────────────

            // Modo Flash — de automático a manual
            PreloadCombo(cmbFlashMode, new[] {
                "TTL  (automático)","Auto aperture flash",
                "Distance priority manual","Manual (control total)",
                "Repeating flash (estroboscópico)","Commander mode",
                "Slow sync (sincronización lenta)",
                "Rear-curtain sync (cortina trasera)",
                "Rear-curtain + slow sync",
                "Red-eye reduction","Red-eye + slow sync",
                "Off (apagado)" }, 0); // TTL

            // Velocidad sincronización flash — de más lenta a más rápida
            PreloadCombo(cmbFlashComp, new[] {
                "1/60 s","1/80 s","1/100 s","1/125 s",
                "1/160 s","1/200 s (máx. sync)","1/250 s (FP auto)" }, 5); // 1/200

            // ── TIMER — valores en TextBoxes (ya definidos en XAML) ──────────
            txtDelay.Text    = "0";
            txtInterval.Text = "5";
            txtShots.Text    = "0";

            // ── FOCO — pasos y stack ─────────────────────────────────────────
            txtFocusStep.Text  = "5";
            txtStackShots.Text = "10";

            // ── ARCHIVOS ─────────────────────────────────────────────────────
            txtOutputFolder.Text = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                "Fotos_NikonD800");

            // ── GPS/EXIF ─────────────────────────────────────────────────────
            txtAuthor.Text      = "Verde Sin Filtro";
            txtCopyright.Text   = "© " + DateTime.Now.Year + " Verde Sin Filtro";
            txtDescription.Text = "";
        }

        private void PreloadCombo(System.Windows.Controls.ComboBox cmb, string[] items, int selectedIndex)
        {
            cmb.Items.Clear();
            foreach (var item in items) cmb.Items.Add(item);
            cmb.SelectedIndex = Math.Min(selectedIndex, items.Length - 1);
        }

        private void InitTimers()
        {
            _lvTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _lvTimer.Tick += LvTimer_Tick;

            _intervTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _intervTimer.Tick += IntervTimer_Tick;

            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _statusTimer.Tick += StatusTimer_Tick;

            _stackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            _stackTimer.Tick += StackTimer_Tick;

            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += (s, e) => lblClock.Text = DateTime.Now.ToString("HH:mm:ss");
            _clockTimer.Start();
        }

        // ════════════════════════════════════════════════════════════════════
        //  CONEXION
        // ════════════════════════════════════════════════════════════════════
        private void BtnConnect_Click(object sender, RoutedEventArgs e)
        {
            if (_manager != null) { DisconnectCamera(); return; }
            ConnectCamera();
        }

        private void ConnectCamera()
        {
            try
            {
                _manager = new NikonManager(_md3Path);
                _manager.DeviceAdded   += Manager_DeviceAdded;
                _manager.DeviceRemoved += Manager_DeviceRemoved;
                SetStatus("BUSCANDO CÁMARA…", "#CC8800");
                Log("SDK iniciado. Conecta la D800 por USB.");
                btnConnect.Content = "DESCONECTAR";
            }
            catch (Exception ex) { Log("Error SDK: " + ex.Message); }
        }

        private void DisconnectCamera()
        {
            StopIntervalometer();
            _stackTimer.Stop(); _stackRunning = false;
            if (_liveViewActive) StopLiveView();
            _statusTimer.Stop();
            _manager?.Shutdown();
            _manager = null; _device = null;
            btnConnect.Content   = "CONECTAR";
            btnLiveView.IsEnabled = false;
            btnCapture.IsEnabled  = false;
            SetStatus("DESCONECTADO", "#555560");
            Log("Cámara desconectada.");
        }

        private void Manager_DeviceAdded(NikonManager sender, NikonDevice device)
        {
            _device = device;
            _device.ImageReady      += Device_ImageReady;
            _device.CaptureComplete += Device_CaptureComplete;
            Dispatcher.Invoke(() =>
            {
                try
                {
                    SetStatus("● " + device.Name, "#1A8A48");
                    Log("✔ Cámara: " + device.Name);
                    btnLiveView.IsEnabled = true;
                    btnCapture.IsEnabled  = true;
                    LoadAllParameters();
                    UpdateCameraStatus();
                    _statusTimer.Start();
                }
                catch (Nikon.NikonException ex)
                {
                    SetStatus("⚠ Error de sesión con la cámara", "#CC3300");
                    Log("✖ Error al abrir sesión con la cámara: " + ex.Message);
                }
            });
        }

        private void Manager_DeviceRemoved(NikonManager sender, NikonDevice device)
        {
            _device = null;
            Dispatcher.Invoke(() =>
            {
                SetStatus("DESCONECTADO", "#555560");
                _lvTimer.Stop(); _statusTimer.Stop();
                _intervRunning = false; _stackRunning = false;
                imgLiveView.Source  = null;
                pnlNoSignal.Visibility = Visibility.Visible;
                btnLiveView.IsEnabled = false;
                btnCapture.IsEnabled  = false;
                Log("⚠ Cámara desconectada inesperadamente.");
            });
        }

        // ════════════════════════════════════════════════════════════════════
        //  PARAMETROS
        // ════════════════════════════════════════════════════════════════════
        private void LoadAllParameters()
        {
            LoadCbx(cmbAperture,  eNkMAIDCapability.kNkMAIDCapability_Aperture);
            LoadCbx(cmbShutter,   eNkMAIDCapability.kNkMAIDCapability_ShutterSpeed);
            LoadCbx(cmbIso,       eNkMAIDCapability.kNkMAIDCapability_Sensitivity);
            LoadCbx(cmbWb,        eNkMAIDCapability.kNkMAIDCapability_WBMode);
            LoadCbx(cmbExpComp,   eNkMAIDCapability.kNkMAIDCapability_ExposureComp);
            LoadCbx(cmbAEB,       eNkMAIDCapability.kNkMAIDCapability_AEBracketingStep);
            LoadCbx(cmbADL,       eNkMAIDCapability.kNkMAIDCapability_Active_D_Lighting);
            LoadCbx(cmbAFMode,    eNkMAIDCapability.kNkMAIDCapability_AFMode);
            LoadCbx(cmbAFArea,    eNkMAIDCapability.kNkMAIDCapability_AFAreaSelector);
            LoadCbx(cmbFlashMode, eNkMAIDCapability.kNkMAIDCapability_FlashMode);
            LoadCbx(cmbFlashComp, eNkMAIDCapability.kNkMAIDCapability_FlashSyncTime);
            Log("Parámetros cargados desde la cámara.");
        }

        private void LoadCbx(System.Windows.Controls.ComboBox cmb, eNkMAIDCapability cap)
        {
            try
            {
                _loading = true;
                NikonEnum e = _device.GetEnum(cap);
                cmb.Items.Clear();
                for (int i = 0; i < e.Length; i++) cmb.Items.Add(e[i].ToString());
                cmb.SelectedIndex = e.Index;
                _loading = false;
            }
            catch
            {
                _loading = false;
                // Mantener valores por defecto si falla
            }
        }

        private void SetEnumSafe(eNkMAIDCapability cap, int idx, string name)
        {
            if (_device == null || idx < 0) return;
            try
            {
                NikonEnum e = _device.GetEnum(cap);
                e.Index = idx; _device.SetEnum(cap, e);
                Log(name + " → " + e[idx]);
            }
            catch (Exception ex) { Log("Error " + name + ": " + ex.Message); }
        }

        // ── Handlers ComboBox ────────────────────────────────────────────────
        private bool _loading = false;
        private void CmbAperture_Changed(object s, System.Windows.Controls.SelectionChangedEventArgs e) { if (!_loading) SetEnumSafe(eNkMAIDCapability.kNkMAIDCapability_Aperture, cmbAperture.SelectedIndex, "Apertura"); }
        private void CmbShutter_Changed(object s, System.Windows.Controls.SelectionChangedEventArgs e)  { if (!_loading) SetEnumSafe(eNkMAIDCapability.kNkMAIDCapability_ShutterSpeed, cmbShutter.SelectedIndex, "Velocidad"); }
        private void CmbIso_Changed(object s, System.Windows.Controls.SelectionChangedEventArgs e)      { if (!_loading) SetEnumSafe(eNkMAIDCapability.kNkMAIDCapability_Sensitivity, cmbIso.SelectedIndex, "ISO"); }
        private void CmbWb_Changed(object s, System.Windows.Controls.SelectionChangedEventArgs e)       { if (!_loading) SetEnumSafe(eNkMAIDCapability.kNkMAIDCapability_WBMode, cmbWb.SelectedIndex, "WB"); }
        private void CmbExpComp_Changed(object s, System.Windows.Controls.SelectionChangedEventArgs e)  { if (!_loading) SetEnumSafe(eNkMAIDCapability.kNkMAIDCapability_ExposureComp, cmbExpComp.SelectedIndex, "Comp.EV"); }
        private void CmbAEB_Changed(object s, System.Windows.Controls.SelectionChangedEventArgs e)      { if (!_loading) SetEnumSafe(eNkMAIDCapability.kNkMAIDCapability_AEBracketingStep, cmbAEB.SelectedIndex, "AEB"); }
        private void CmbADL_Changed(object s, System.Windows.Controls.SelectionChangedEventArgs e)      { if (!_loading) SetEnumSafe(eNkMAIDCapability.kNkMAIDCapability_Active_D_Lighting, cmbADL.SelectedIndex, "ADL"); }
        private void CmbAFMode_Changed(object s, System.Windows.Controls.SelectionChangedEventArgs e)   { if (!_loading) SetEnumSafe(eNkMAIDCapability.kNkMAIDCapability_AFMode, cmbAFMode.SelectedIndex, "AF Mode"); }
        private void CmbAFArea_Changed(object s, System.Windows.Controls.SelectionChangedEventArgs e)   { if (!_loading) SetEnumSafe(eNkMAIDCapability.kNkMAIDCapability_AFAreaSelector, cmbAFArea.SelectedIndex, "AF Area"); }
        private void CmbFlashMode_Changed(object s, System.Windows.Controls.SelectionChangedEventArgs e){ if (!_loading) SetEnumSafe(eNkMAIDCapability.kNkMAIDCapability_FlashMode, cmbFlashMode.SelectedIndex, "Flash Mode"); }
        private void CmbFlashComp_Changed(object s, System.Windows.Controls.SelectionChangedEventArgs e){ if (!_loading) SetEnumSafe(eNkMAIDCapability.kNkMAIDCapability_FlashSyncTime, cmbFlashComp.SelectedIndex, "Flash Sync"); }

        // ════════════════════════════════════════════════════════════════════
        //  LIVE VIEW
        // ════════════════════════════════════════════════════════════════════
        private void BtnLiveView_Click(object sender, RoutedEventArgs e)
        {
            if (_device == null) return;
            if (_liveViewActive) StopLiveView(); else StartLiveView();
        }

        private void StartLiveView()
        {
            try
            {
                _device.LiveViewEnabled = true;
                _liveViewActive = true;
                _lvTimer.Start();
                btnLiveView.Content = "⏹  STOP LIVE VIEW";
                pnlNoSignal.Visibility = Visibility.Collapsed;
                dotLV.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(34, 170, 85));
                SetStatus("LIVE VIEW ACTIVO", "#FF9500");
                Log("Live View activado.");
            }
            catch (Exception ex) { Log("Error Live View: " + ex.Message); }
        }

        private void StopLiveView()
        {
            try
            {
                _lvTimer.Stop();
                _device.LiveViewEnabled = false;
                _liveViewActive = false;
                btnLiveView.Content = "▶  LIVE VIEW";
                imgLiveView.Source  = null;
                imgHistogram.Source = null;
                lblExposureWarn.Text = "";
                pnlNoSignal.Visibility = Visibility.Visible;
                dotLV.Fill = new SolidColorBrush(System.Windows.Media.Color.FromRgb(26, 102, 51));
                SetStatus("LIVE VIEW DETENIDO", "#555560");
            }
            catch (Exception ex) { Log("Error stop LV: " + ex.Message); }
        }

        private void LvTimer_Tick(object sender, EventArgs e)
        {
            if (_device == null || !_liveViewActive) return;
            try
            {
                NikonLiveViewImage lv = _device.GetLiveViewImage();
                if (lv == null) return;
                using (var ms = new MemoryStream(lv.JpegBuffer))
                {
                    var bmp = new Bitmap(ms);
                    imgLiveView.Source = BitmapToBitmapSource(bmp);
                    ComputeHistogram(bmp);
                    DrawHistogram();
                    bmp.Dispose();
                }
            }
            catch { }
        }

        // ════════════════════════════════════════════════════════════════════
        //  HISTOGRAMA
        // ════════════════════════════════════════════════════════════════════
        private void ComputeHistogram(Bitmap bmp)
        {
            Array.Clear(_histR, 0, 256); Array.Clear(_histG, 0, 256); Array.Clear(_histB, 0, 256);
            for (int y = 0; y < bmp.Height; y += 4)
                for (int x = 0; x < bmp.Width; x += 4)
                { var c = bmp.GetPixel(x, y); _histR[c.R]++; _histG[c.G]++; _histB[c.B]++; }
        }

        private void DrawHistogram()
        {
            int w = 600, h = 150;
            using (var hist = new Bitmap(w, h))
            using (var g    = Graphics.FromImage(hist))
            {
                g.Clear(System.Drawing.Color.FromArgb(8, 8, 8));
                int maxVal = 1;
                for (int i = 0; i < 256; i++)
                { if (_histR[i] > maxVal) maxVal = _histR[i]; if (_histG[i] > maxVal) maxVal = _histG[i]; if (_histB[i] > maxVal) maxVal = _histB[i]; }

                for (int i = 0; i < 256; i++)
                {
                    int xp = i * w / 256;
                    int bw = Math.Max(1, w / 256);
                    int barR = (int)((double)_histR[i] / maxVal * h);
                    int barG = (int)((double)_histG[i] / maxVal * h);
                    int barB = (int)((double)_histB[i] / maxVal * h);
                    using (var br = new SolidBrush(System.Drawing.Color.FromArgb(100, 220, 50, 50)))  g.FillRectangle(br, xp, h - barR, bw, barR);
                    using (var bg = new SolidBrush(System.Drawing.Color.FromArgb(100, 50, 220, 50)))   g.FillRectangle(bg, xp, h - barG, bw, barG);
                    using (var bb = new SolidBrush(System.Drawing.Color.FromArgb(100, 50, 100, 220)))  g.FillRectangle(bb, xp, h - barB, bw, barB);
                }
                // Grid lines
                using (var pen = new System.Drawing.Pen(System.Drawing.Color.FromArgb(30, 255, 255, 255), 1))
                { g.DrawLine(pen, w/4, 0, w/4, h); g.DrawLine(pen, w/2, 0, w/2, h); g.DrawLine(pen, 3*w/4, 0, 3*w/4, h); }

                imgHistogram.Source = BitmapToBitmapSource(hist);
                bool overexp = _histR[255] > 50 || _histG[255] > 50 || _histB[255] > 50;
                lblExposureWarn.Text = overexp ? "⚠ SOBREXPOSICIÓN" : "";
            }
        }

        // ════════════════════════════════════════════════════════════════════
        //  DISPARO
        // ════════════════════════════════════════════════════════════════════
        private void BtnCapture_Click(object sender, RoutedEventArgs e)
        {
            if (_device == null) return;
            try { _device.Capture(); Log("Disparando..."); }
            catch (Exception ex) { Log("Error disparo: " + ex.Message); }
        }

        private void Device_CaptureComplete(NikonDevice sender, int data) => Log("✔ Captura completada.");

        // ════════════════════════════════════════════════════════════════════
        //  DESCARGA IMAGEN
        // ════════════════════════════════════════════════════════════════════
        private void Device_ImageReady(NikonDevice sender, NikonImage image)
        {
            try
            {
                string session = "", outFolder = "", numFmt = "D3";
                bool separateRaw = false, useTs = false;
                Dispatcher.Invoke(() =>
                {
                    session     = txtSession.Text.Trim();
                    outFolder   = txtOutputFolder.Text.Trim();
                    separateRaw = chkSeparateRaw.IsChecked == true;
                    useTs       = chkTimestamp.IsChecked == true;
                    numFmt      = cmbNumberFormat.SelectedIndex == 1 ? "D4"
                                : cmbNumberFormat.SelectedIndex == 2 ? "D5" : "D3";
                });

                string sessionName = string.IsNullOrWhiteSpace(session) ? "Sesion" : SanitizeFileName(session);
                if (string.IsNullOrWhiteSpace(outFolder))
                    outFolder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "Fotos_NikonD800");

                string dateFolder = DateTime.Now.ToString("yyyy-MM-dd");
                string basePath   = System.IO.Path.Combine(outFolder, dateFolder);
                string ext        = ".jpg";
                if (separateRaw) basePath = System.IO.Path.Combine(basePath, "JPEG");
                Directory.CreateDirectory(basePath);

                string timeStr  = useTs ? "_" + DateTime.Now.ToString("HHmmss") : "";
                string fileName = sessionName + "_" + _imageCounter.ToString(numFmt) + timeStr + ext;
                string fullPath = System.IO.Path.Combine(basePath, fileName);

                File.WriteAllBytes(fullPath, image.Buffer);
                WriteExifMetadata(fullPath);
                _imageCounter++;

                byte[] buf = image.Buffer;
                string savedPath = basePath;
                Dispatcher.Invoke(() =>
                {
                    try
                    {
                        using (var ms = new MemoryStream(buf))
                            imgLastShot.Source = BitmapFrame.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    }
                    catch { }
                    lblCounter.Text  = (_imageCounter - 1).ToString();
                    lblShutterCount.Text = (_imageCounter - 1) + " disparos";
                    btnOpenFolder.Tag    = savedPath;
                    btnOpenFolder.IsEnabled = true;
                    Log("💾 " + fileName);
                    SetStatus("ÚLTIMA: " + fileName, "#FF9500");
                });
            }
            catch (Exception ex) { Dispatcher.Invoke(() => Log("Error guardando: " + ex.Message)); }
        }

        private void WriteExifMetadata(string filePath)
        {
            try
            {
                using (var img = System.Drawing.Image.FromFile(filePath))
                {
                    if (img.PropertyItems.Length == 0) return;
                    Action<int, string> setTag = (id, val) =>
                    {
                        try
                        {
                            var p = img.PropertyItems[0];
                            p.Id = id; p.Type = 2;
                            var b = System.Text.Encoding.ASCII.GetBytes(val + "\0");
                            p.Value = b; p.Len = b.Length;
                            img.SetPropertyItem(p);
                        }
                        catch { }
                    };
                    string author = "", copyright = "", desc = "";
                    Dispatcher.Invoke(() => { author = txtAuthor.Text; copyright = txtCopyright.Text; desc = txtDescription.Text; });
                    if (!string.IsNullOrWhiteSpace(author))    setTag(0x013B, author);
                    if (!string.IsNullOrWhiteSpace(copyright)) setTag(0x8298, copyright);
                    if (!string.IsNullOrWhiteSpace(desc))      setTag(0x010E, desc);
                    if (_gpsValid) setTag(0x9286, "GPS:" + _gpsLat.ToString("F6") + "," + _gpsLon.ToString("F6"));
                    string tmp = filePath + ".tmp";
                    img.Save(tmp, ImageFormat.Jpeg);
                    File.Delete(filePath);
                    File.Move(tmp, filePath);
                }
            }
            catch { }
        }

        private static string SanitizeFileName(string n) { foreach (char c in System.IO.Path.GetInvalidFileNameChars()) n = n.Replace(c, '_'); return n; }

        // ════════════════════════════════════════════════════════════════════
        //  INTERVALOMETRO
        // ════════════════════════════════════════════════════════════════════
        private void BtnInterv_Click(object sender, RoutedEventArgs e)
        { if (_intervRunning) StopIntervalometer(); else StartIntervalometer(); }

        private void StartIntervalometer()
        {
            if (_device == null) { Log("Conecta la cámara."); return; }
            int delay    = ParseInt(txtDelay.Text, 0);
            int interval = ParseInt(txtInterval.Text, 5);
            if (interval < 1) { Log("Intervalo mínimo: 1 seg."); return; }
            _intervShootCount = 0; _intervElapsed = 0; _intervRunning = true;
            _intervInDelay = delay > 0;
            pbInterv.Maximum = _intervInDelay ? delay : interval;
            pbInterv.Value   = 0;
            btnInterv.Content   = "⏹  DETENER SECUENCIA";
            lblIntervStatus.Text = "Iniciando...";
            Log("Intervalómetro: retardo=" + delay + "s  intervalo=" + interval + "s  disparos=" + txtShots.Text);
            _intervTimer.Start();
        }

        private void StopIntervalometer()
        {
            _intervTimer.Stop(); _intervRunning = false;
            btnInterv.Content    = "▶  INICIAR SECUENCIA";
            lblIntervStatus.Text = "Detenido  (" + _intervShootCount + " disparos)";
            pbInterv.Value = 0;
            Log("Intervalómetro detenido. Disparos: " + _intervShootCount);
        }

        private void IntervTimer_Tick(object sender, EventArgs e)
        {
            if (!_intervRunning || _device == null) return;
            int delay    = ParseInt(txtDelay.Text, 0);
            int interval = ParseInt(txtInterval.Text, 5);
            int maxShots = ParseInt(txtShots.Text, 0);
            _intervElapsed++;
            if (_intervInDelay)
            {
                pbInterv.Maximum = delay; pbInterv.Value = Math.Min(_intervElapsed, delay);
                lblIntervStatus.Text = "Retardo: " + (delay - _intervElapsed) + "s...";
                if (_intervElapsed >= delay) { _intervInDelay = false; _intervElapsed = 0; pbInterv.Maximum = interval; FireShot(maxShots); }
            }
            else
            {
                pbInterv.Maximum = interval; pbInterv.Value = Math.Min(_intervElapsed, interval);
                lblIntervStatus.Text = "Siguiente en " + (interval - _intervElapsed) + "s  [" + _intervShootCount + " realizados]";
                if (_intervElapsed >= interval) { _intervElapsed = 0; pbInterv.Value = 0; FireShot(maxShots); }
            }
        }

        private void FireShot(int maxShots)
        {
            try { _device.Capture(); _intervShootCount++; Log("Disparo #" + _intervShootCount); if (maxShots > 0 && _intervShootCount >= maxShots) { lblIntervStatus.Text = "Completado: " + _intervShootCount + " disparos"; StopIntervalometer(); } }
            catch (Exception ex) { Log("Error disparo: " + ex.Message); StopIntervalometer(); }
        }

        // ════════════════════════════════════════════════════════════════════
        //  ESTADO CAMARA
        // ════════════════════════════════════════════════════════════════════
        private void StatusTimer_Tick(object sender, EventArgs e) => UpdateCameraStatus();

        private void UpdateCameraStatus()
        {
            if (_device == null) return;
            try
            {
                try { int bat = _device.GetInteger(eNkMAIDCapability.kNkMAIDCapability_BatteryLevel); lblBattery.Text = "BATERÍA  " + bat + "%"; pbBattery.Value = Math.Min(100, Math.Max(0, bat)); } catch { lblBattery.Text = "BATERÍA  —"; }
                try { NikonEnum e = _device.GetEnum(eNkMAIDCapability.kNkMAIDCapability_ExposureMode); lblExposureMode.Text = "Modo  " + e[e.Index]; } catch { }
                try { NikonEnum e = _device.GetEnum(eNkMAIDCapability.kNkMAIDCapability_SaveMedia); lblSaveTarget.Text = "Destino  " + e[e.Index]; } catch { }
            }
            catch { }
        }

        // ════════════════════════════════════════════════════════════════════
        //  FOCO
        // ════════════════════════════════════════════════════════════════════
        private void BtnFocusNear_Click(object sender, RoutedEventArgs e) => MoveFocus(-ParseInt(txtFocusStep.Text, 5));
        private void BtnFocusFar_Click(object sender, RoutedEventArgs e)  => MoveFocus(ParseInt(txtFocusStep.Text, 5));

        private void MoveFocus(int steps)
        {
            if (_device == null) return;
            try { _device.SetInteger(eNkMAIDCapability.kNkMAIDCapability_FocusMove, steps); Log("Foco: " + (steps > 0 ? "+" : "") + steps); }
            catch (Exception ex) { Log("Error foco: " + ex.Message); }
        }

        private void BtnFocusStack_Click(object sender, RoutedEventArgs e)
        {
            if (_stackRunning) { _stackTimer.Stop(); _stackRunning = false; btnFocusStack.Content = "▶  INICIAR FOCUS STACK"; lblStackStatus.Text = "Detenido"; return; }
            if (_device == null) { Log("Conecta la cámara."); return; }
            _stackCount = 0; _stackRunning = true;
            btnFocusStack.Content = "⏹  DETENER STACK";
            Log("Focus stack: " + txtStackShots.Text + " fotos, paso " + txtFocusStep.Text);
            _stackTimer.Start();
        }

        private void StackTimer_Tick(object sender, EventArgs e)
        {
            if (!_stackRunning || _device == null) return;
            int total = ParseInt(txtStackShots.Text, 10), step = ParseInt(txtFocusStep.Text, 5);
            if (_stackCount >= total) { _stackTimer.Stop(); _stackRunning = false; btnFocusStack.Content = "▶  INICIAR FOCUS STACK"; lblStackStatus.Text = "Completado: " + _stackCount + " fotos"; Log("Focus stack completado."); return; }
            try { if (_stackCount > 0) MoveFocus(step); _device.Capture(); _stackCount++; lblStackStatus.Text = "Stack: " + _stackCount + "/" + total; Log("Stack foto " + _stackCount + "/" + total); }
            catch (Exception ex) { Log("Error stack: " + ex.Message); _stackTimer.Stop(); _stackRunning = false; }
        }

        // ════════════════════════════════════════════════════════════════════
        //  EXPOSICION
        // ════════════════════════════════════════════════════════════════════
        private void BtnAELock_Click(object sender, RoutedEventArgs e)
        {
            if (_device == null) return;
            try
            {
                _aeLocked = !_aeLocked;
                _device.SetBoolean(eNkMAIDCapability.kNkMAIDCapability_LockExposure, _aeLocked);
                btnAELock.Content = _aeLocked ? "🔒  AE-LOCK: ON" : "🔓  AE-LOCK: OFF";
                Log("AE Lock: " + (_aeLocked ? "ON" : "OFF"));
            }
            catch (Exception ex) { Log("Error AE Lock: " + ex.Message); }
        }

        // ════════════════════════════════════════════════════════════════════
        //  FLASH
        // ════════════════════════════════════════════════════════════════════
        private void BtnApplyFlash_Click(object sender, RoutedEventArgs e)
        {
            SetEnumSafe(eNkMAIDCapability.kNkMAIDCapability_FlashMode, cmbFlashMode.SelectedIndex, "Flash");
            Log("Flash configurado.");
        }

        private void BtnFlashOff_Click(object sender, RoutedEventArgs e)
        {
            if (_device == null) return;
            try
            {
                NikonEnum e2 = _device.GetEnum(eNkMAIDCapability.kNkMAIDCapability_FlashMode);
                for (int i = 0; i < e2.Length; i++)
                    if (e2[i].ToString().ToLower().Contains("off") || e2[i].ToString().ToLower().Contains("not"))
                    { e2.Index = i; _device.SetEnum(eNkMAIDCapability.kNkMAIDCapability_FlashMode, e2); cmbFlashMode.SelectedIndex = i; Log("Flash: APAGADO."); return; }
                Log("Flash: modo 'Off' no encontrado.");
            }
            catch (Exception ex) { Log("Error flash off: " + ex.Message); }
        }

        // ════════════════════════════════════════════════════════════════════
        //  GPS
        // ════════════════════════════════════════════════════════════════════
        private void BtnGps_Click(object sender, RoutedEventArgs e)
        {
            lblGpsStatus.Text = "Buscando GPS...";
            try
            {
                var watcher = new System.Device.Location.GeoCoordinateWatcher();
                watcher.TryStart(false, TimeSpan.FromSeconds(5));
                var coord = watcher.Position.Location; watcher.Stop();
                if (!coord.IsUnknown) { _gpsLat = coord.Latitude; _gpsLon = coord.Longitude; _gpsValid = true; lblGpsStatus.Text = _gpsLat.ToString("F4") + ", " + _gpsLon.ToString("F4"); lblGpsStatus.Foreground = new SolidColorBrush(System.Windows.Media.Color.FromRgb(26, 138, 72)); Log("GPS: " + lblGpsStatus.Text); }
                else { _gpsValid = false; lblGpsStatus.Text = "GPS no disponible"; }
            }
            catch (Exception ex) { _gpsValid = false; lblGpsStatus.Text = "GPS error"; Log("GPS: " + ex.Message); }
        }

        // ════════════════════════════════════════════════════════════════════
        //  ARCHIVOS
        // ════════════════════════════════════════════════════════════════════
        private void BtnChooseFolder_Click(object sender, RoutedEventArgs e)
        {
            using (var dlg = new System.Windows.Forms.FolderBrowserDialog())
            {
                dlg.SelectedPath = txtOutputFolder.Text;
                if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                    txtOutputFolder.Text = dlg.SelectedPath;
            }
        }

        private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            string p = btnOpenFolder.Tag?.ToString();
            if (!string.IsNullOrEmpty(p) && Directory.Exists(p))
                System.Diagnostics.Process.Start("explorer.exe", p);
        }

        // ════════════════════════════════════════════════════════════════════
        //  CIERRE
        // ════════════════════════════════════════════════════════════════════
        protected override void OnClosed(EventArgs e)
        {
            StopIntervalometer(); _stackTimer?.Stop(); _lvTimer?.Stop(); _statusTimer?.Stop();
            try { if (_liveViewActive && _device != null) _device.LiveViewEnabled = false; } catch { }
            _manager?.Shutdown();
            base.OnClosed(e);
        }

        // ════════════════════════════════════════════════════════════════════
        //  HELPERS
        // ════════════════════════════════════════════════════════════════════
        private void Log(string msg)
        {
            Dispatcher.Invoke(() =>
            {
                lblLog.Text += "[" + DateTime.Now.ToString("HH:mm:ss") + "]  " + msg + "\n";
                svLog.ScrollToEnd();
            });
        }

        private void SetStatus(string msg, string hexColor = "#8A8A96")
        {
            lblStatus.Text = msg;
            try
            {
                var c = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hexColor);
                lblStatus.Foreground = new SolidColorBrush(c);
                dotStatus.Fill       = new SolidColorBrush(c);
            }
            catch { }
        }

        private static BitmapSource BitmapToBitmapSource(Bitmap bmp)
        {
            var hBitmap = bmp.GetHbitmap();
            try { return System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); }
            finally { DeleteObject(hBitmap); }
        }

        private static int ParseInt(string s, int def) { return int.TryParse(s, out int v) ? v : def; }

        // ════════════════════════════════════════════════════════════════════
        //  LIVE VIEW ZOOM WINDOW
        // ════════════════════════════════════════════════════════════════════
        private void imgLiveView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.ClickCount != 2) return;
            if (_lvZoomWindow != null) { _lvZoomWindow.Activate(); return; }

            // ── Root grid ────────────────────────────────────────────────────
            var root = new System.Windows.Controls.Grid();
            root.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = GridLength.Auto });

            // ── Zoomed image — bound to imgLiveView.Source for live updates ──
            _lvZoomScale = new System.Windows.Media.ScaleTransform(1.0, 1.0);

            var zoomImg = new System.Windows.Controls.Image
            {
                Stretch             = Stretch.Uniform,
                LayoutTransform     = _lvZoomScale,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Center,
            };
            // Binding propagates every new frame automatically — no manual push needed
            zoomImg.SetBinding(
                System.Windows.Controls.Image.SourceProperty,
                new System.Windows.Data.Binding("Source") { Source = imgLiveView });

            var scroll = new System.Windows.Controls.ScrollViewer
            {
                Content = zoomImg,
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(6, 6, 8)),
                HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility   = System.Windows.Controls.ScrollBarVisibility.Auto,
            };
            System.Windows.Controls.Grid.SetRow(scroll, 0);
            root.Children.Add(scroll);

            // ── Toolbar ───────────────────────────────────────────────────────
            var toolbar = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                Background  = new SolidColorBrush(System.Windows.Media.Color.FromRgb(26, 26, 30)),
                Height      = 44,
            };

            var lblTitle = new System.Windows.Controls.TextBlock
            {
                Text              = "LIVE VIEW ZOOM",
                Foreground        = new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 149, 0)),
                FontSize          = 10,
                FontWeight        = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin            = new Thickness(14, 0, 16, 0),
            };

            var lblZoomVal = new System.Windows.Controls.TextBlock
            {
                Text              = "1.0x",
                Foreground        = new SolidColorBrush(System.Windows.Media.Color.FromRgb(232, 232, 240)),
                FontSize          = 12,
                FontWeight        = FontWeights.SemiBold,
                Width             = 42,
                TextAlignment     = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin            = new Thickness(0, 0, 10, 0),
            };

            var slider = new System.Windows.Controls.Slider
            {
                Minimum             = 0.5,
                Maximum             = 4.0,
                Value               = 1.0,
                Width               = 230,
                TickFrequency       = 0.5,
                IsSnapToTickEnabled = false,
                VerticalAlignment   = VerticalAlignment.Center,
                Margin              = new Thickness(0, 0, 10, 0),
                Foreground          = new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 149, 0)),
            };
            slider.ValueChanged += (s, ev) =>
            {
                if (_lvZoomScale == null) return;
                _lvZoomScale.ScaleX = ev.NewValue;
                _lvZoomScale.ScaleY = ev.NewValue;
                lblZoomVal.Text     = ev.NewValue.ToString("F1") + "x";
            };

            var btnReset = new System.Windows.Controls.Button
            {
                Content         = "1:1",
                Width           = 36,
                Height          = 26,
                Margin          = new Thickness(0, 0, 10, 0),
                Cursor          = System.Windows.Input.Cursors.Hand,
                Background      = new SolidColorBrush(System.Windows.Media.Color.FromRgb(34, 34, 40)),
                Foreground      = new SolidColorBrush(System.Windows.Media.Color.FromRgb(232, 232, 240)),
                BorderBrush     = new SolidColorBrush(System.Windows.Media.Color.FromRgb(46, 46, 58)),
                BorderThickness = new Thickness(1),
                FontSize        = 10,
                FontWeight      = FontWeights.SemiBold,
            };
            btnReset.Click += (s, ev) => slider.Value = 1.0;

            var btnClose = new System.Windows.Controls.Button
            {
                Content         = "✕  CERRAR",
                Height          = 26,
                Padding         = new Thickness(12, 0, 12, 0),
                Margin          = new Thickness(0, 0, 14, 0),
                Cursor          = System.Windows.Input.Cursors.Hand,
                Background      = new SolidColorBrush(System.Windows.Media.Color.FromRgb(170, 40, 40)),
                Foreground      = System.Windows.Media.Brushes.White,
                BorderThickness = new Thickness(0),
                FontSize        = 10,
                FontWeight      = FontWeights.Bold,
            };

            toolbar.Children.Add(lblTitle);
            toolbar.Children.Add(lblZoomVal);
            toolbar.Children.Add(slider);
            toolbar.Children.Add(btnReset);
            toolbar.Children.Add(btnClose);
            System.Windows.Controls.Grid.SetRow(toolbar, 1);
            root.Children.Add(toolbar);

            // ── Window ────────────────────────────────────────────────────────
            _lvZoomWindow = new Window
            {
                Title                 = "Live View Zoom — Nikon D800",
                Width                 = 900,
                Height                = 650,
                MinWidth              = 400,
                MinHeight             = 300,
                Background            = new SolidColorBrush(System.Windows.Media.Color.FromRgb(17, 17, 19)),
                Content               = root,
                Owner                 = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
            };

            btnClose.Click       += (s, ev) => _lvZoomWindow.Close();
            _lvZoomWindow.KeyDown += (s, ev) =>
            {
                if (ev.Key == System.Windows.Input.Key.Escape) _lvZoomWindow.Close();
            };
            _lvZoomWindow.Closed += (s, ev) =>
            {
                _lvZoomWindow = null;
                _lvZoomScale  = null;
            };

            _lvZoomWindow.Show();
        }

        // ════════════════════════════════════════════════════════════════════
        //  LAST SHOT FULLSCREEN POPUP
        // ════════════════════════════════════════════════════════════════════
        private void imgLastShot_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2 && imgLastShot.Source != null)
                OpenFullscreenPopup(imgLastShot.Source);
        }

        private void OpenFullscreenPopup(ImageSource source)
        {
            var popup = new Window
            {
                WindowStyle   = WindowStyle.None,
                WindowState   = WindowState.Maximized,
                Background    = System.Windows.Media.Brushes.Black,
                ShowInTaskbar = false,
                Topmost       = true,
                ResizeMode    = ResizeMode.NoResize,
            };

            var img = new System.Windows.Controls.Image
            {
                Source              = source,
                Stretch             = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment   = VerticalAlignment.Center,
            };

            popup.Content = img;
            popup.MouseDown += (s, ev) => popup.Close();
            popup.KeyDown   += (s, ev) =>
            {
                if (ev.Key == System.Windows.Input.Key.Escape) popup.Close();
            };

            popup.ShowDialog();
        }
    }
}
