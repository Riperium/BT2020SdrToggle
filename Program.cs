using NvAPIWrapper;
using NvAPIWrapper.Display;
using NvAPIWrapper.Native.Display;
using NvAPIWrapper.Native.Display.Structures;
using System.Runtime.InteropServices;

namespace BT2020SdrToggle;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        NVIDIA.Initialize();

        try
        {
            var displays = Display.GetDisplays()
                .Where(display => display.DisplayDevice.ConnectionType ==
                    NvAPIWrapper.Native.GPU.MonitorConnectionType.HDMI)
                .ToArray();

            if (displays.Length == 0)
            {
                MessageBox.Show(
                    "No se detectaron pantallas HDMI NVIDIA. NvAPI_Disp_InfoFrameControl envía el AVI InfoFrame de HDMI.",
                    "BT.2020 SDR",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            Application.Run(new ToggleForm(displays));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Error de NVAPI: {ex.Message}", "BT.2020 SDR",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            NVIDIA.Unload();
        }
    }
}

internal sealed class ToggleForm : Form
{
    private const int HotkeyId = 1;
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModNoRepeat = 0x4000;
    // The pinned NuGet enum omits the named BT2020 member; NVAPI's AVI code for it is 6.
    private const InfoFrameVideoExtendedColorimetry Bt2020ExtendedColorimetry =
        (InfoFrameVideoExtendedColorimetry)6;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly ComboBox _displays = new();
    private readonly Label _status = new();
    private readonly NotifyIcon _trayIcon;
    private readonly Dictionary<Display, FrameSnapshot> _initialFrames = new();
    private readonly HashSet<Display> _bt2020Active = new();
    private bool _exitRequested;
    private bool _hotkeyRegistered;

    public ToggleForm(Display[] displays)
    {
        Text = "BT.2020 SDR - HDMI InfoFrame";
        ClientSize = new Size(820, 440);
        MinimumSize = new Size(740, 400);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterScreen;

        _displays.DropDownStyle = ComboBoxStyle.DropDownList;
        _displays.DisplayMember = nameof(Display.Name);
        _displays.Items.AddRange(displays);
        var primaryDisplayName = Screen.PrimaryScreen?.DeviceName;
        var primaryIndex = Array.FindIndex(displays, display => display.Name == primaryDisplayName);
        _displays.SelectedIndex = primaryIndex >= 0 ? primaryIndex : 0;
        _displays.Dock = DockStyle.Fill;

        foreach (var display in displays)
        {
            var device = display.DisplayDevice;
            var originalOverride = device.HDMIVideoFrameOverrideInformation;
            var originalCurrent = device.HDMIVideoFrameCurrentInformation;
            if (!originalOverride.HasValue && !originalCurrent.HasValue)
                throw new InvalidOperationException($"No se pudo leer el AVI InfoFrame de {display.Name}.");

            _initialFrames[display] = new FrameSnapshot(originalOverride, originalCurrent);
        }

        var bt2020Button = new Button
        {
            Text = "Enviar flag BT.2020",
            Dock = DockStyle.Fill,
            AutoSize = false,
            Font = new Font(Font.FontFamily, 11, FontStyle.Regular),
            Margin = new Padding(8)
        };
        bt2020Button.Click += (_, _) => RunForSelectedDisplay(EnableBt2020);

        var normalButton = new Button
        {
            Text = "Restaurar InfoFrame inicial",
            Dock = DockStyle.Fill,
            AutoSize = false,
            Font = new Font(Font.FontFamily, 11, FontStyle.Regular),
            Margin = new Padding(8)
        };
        normalButton.Click += (_, _) => RunForSelectedDisplay(RestoreInitialFrame);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(28),
            ColumnCount = 2,
            RowCount = 4
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var heading = new Label
        {
            Text = "Selecciona la pantalla HDMI NVIDIA:",
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(3)
        };
        layout.Controls.Add(heading, 0, 0);
        layout.SetColumnSpan(heading, 2);
        layout.Controls.Add(_displays, 0, 1);
        layout.SetColumnSpan(_displays, 2);
        layout.Controls.Add(bt2020Button, 0, 2);
        layout.Controls.Add(normalButton, 1, 2);

        _status.Text = "Atajo: Ctrl+Shift+Alt+B alterna BT.2020 y el AVI InfoFrame inicial.\r\nNo modifica ColorData ni HDR.";
        _status.AutoSize = false;
        _status.Dock = DockStyle.Fill;
        _status.TextAlign = ContentAlignment.TopLeft;
        _status.Margin = new Padding(8, 16, 8, 8);
        layout.Controls.Add(_status, 0, 3);
        layout.SetColumnSpan(_status, 2);
        Controls.Add(layout);

        var trayMenu = new ContextMenuStrip();
        trayMenu.Items.Add("Abrir", null, (_, _) => ShowWindow());
        trayMenu.Items.Add("Salir", null, (_, _) =>
        {
            _exitRequested = true;
            Close();
        });
        _trayIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "BT.2020 HDMI InfoFrame - Ctrl+Shift+Alt+B",
            ContextMenuStrip = trayMenu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => ShowWindow();

        Shown += (_, _) =>
        {
            Hide();
            ShowHotkeyRegistrationStatus();
        };

        FormClosing += (_, e) =>
        {
            if (!_exitRequested && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            RestoreAll();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _hotkeyRegistered = RegisterHotKey(
            Handle,
            HotkeyId,
            ModControl | ModShift | ModAlt | ModNoRepeat,
            (uint)Keys.B);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == HotkeyId)
        {
            RunForSelectedDisplay(ToggleColorimetry);
            return;
        }

        base.WndProc(ref m);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (_hotkeyRegistered)
            UnregisterHotKey(Handle, HotkeyId);

        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        base.OnFormClosed(e);
    }

    private void ShowHotkeyRegistrationStatus()
    {
        if (!_hotkeyRegistered)
        {
            _trayIcon.BalloonTipTitle = "Atajo no disponible";
            _trayIcon.BalloonTipText = "No se pudo registrar Ctrl+Shift+Alt+B; puede estar en uso por otra aplicación.";
            _trayIcon.BalloonTipIcon = ToolTipIcon.Warning;
            _trayIcon.ShowBalloonTip(5000);
        }
    }

    private void ShowWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void RunForSelectedDisplay(Action<Display> action)
    {
        if (_displays.SelectedItem is not Display display)
            return;

        try
        {
            action(display);
        }
        catch (Exception ex)
        {
            _status.Text = $"No se pudo cambiar el AVI InfoFrame: {ex.Message}";
            _trayIcon.BalloonTipTitle = "Error de NvAPI_Disp_InfoFrameControl";
            _trayIcon.BalloonTipText = ex.Message;
            _trayIcon.BalloonTipIcon = ToolTipIcon.Error;
            _trayIcon.ShowBalloonTip(5000);
        }
    }

    private void ToggleColorimetry(Display display)
    {
        if (_bt2020Active.Contains(display))
        {
            RestoreInitialFrame(display);
            _status.Text = $"AVI InfoFrame inicial restaurado en {display.Name}.";
        }
        else
        {
            EnableBt2020(display);
        }

        _trayIcon.BalloonTipTitle = "BT.2020 HDMI InfoFrame";
        _trayIcon.BalloonTipText = _status.Text;
        _trayIcon.BalloonTipIcon = ToolTipIcon.Info;
        _trayIcon.ShowBalloonTip(2000);
    }

    private void EnableBt2020(Display display)
    {
        var device = display.DisplayDevice;
        var frame = device.HDMIVideoFrameOverrideInformation ?? device.HDMIVideoFrameCurrentInformation;
        if (!frame.HasValue)
            throw new InvalidOperationException($"No se pudo leer el AVI InfoFrame de {display.Name}.");

        device.SetHDMIVideoFrameInformation(WithBt2020(frame.Value), true);
        _bt2020Active.Add(display);
        _status.Text = $"Flag BT.2020 enviado mediante NvAPI_Disp_InfoFrameControl a {display.Name}.";
    }

    private void RestoreInitialFrame(Display display)
    {
        var device = display.DisplayDevice;
        var initial = _initialFrames[display];
        if (initial.Override.HasValue)
        {
            device.SetHDMIVideoFrameInformation(initial.Override.Value, true);
        }
        else
        {
            device.ResetHDMIVideoFrameInformation();
            if (initial.Current.HasValue)
                device.SetHDMIVideoFrameInformation(initial.Current.Value);
        }

        _bt2020Active.Remove(display);
    }

    private static InfoFrameVideo WithBt2020(InfoFrameVideo frame)
    {
        return new InfoFrameVideo(
            frame.VideoIdentificationCode ?? 0xFF,
            frame.PixelRepetition,
            frame.ColorFormat,
            InfoFrameVideoColorimetry.UseExtendedColorimetry,
            Bt2020ExtendedColorimetry,
            frame.RGBQuantization,
            frame.YCCQuantization,
            frame.ContentMode,
            frame.ContentType,
            frame.ScanInfo,
            frame.IsActiveFormatInfoPresent,
            frame.ActiveFormatAspectRatio,
            frame.PictureAspectRatio,
            frame.NonUniformPictureScaling,
            frame.BarInfo,
            frame.TopBar,
            frame.BottomBar,
            frame.LeftBar,
            frame.RightBar);
    }

    private void RestoreAll()
    {
        foreach (var display in _bt2020Active.ToArray())
        {
            try
            {
                RestoreInitialFrame(display);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"No se pudo restaurar {display.Name}: {ex.Message}",
                    "BT.2020 SDR", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private sealed record FrameSnapshot(InfoFrameVideo? Override, InfoFrameVideo? Current);
}
