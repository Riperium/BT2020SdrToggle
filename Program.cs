using NvAPIWrapper;
using NvAPIWrapper.Display;
using NvAPIWrapper.Native.Display;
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
            var displays = Display.GetDisplays();
            if (displays.Length == 0)
            {
                MessageBox.Show("No se encontraron pantallas NVIDIA.");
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

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly ComboBox _displays = new();
    private readonly Label _status = new();
    private readonly NotifyIcon _trayIcon;
    private readonly Dictionary<Display, ColorDataColorimetry> _initialColorimetry = new();
    private readonly HashSet<Display> _bt2020Active = new();
    private bool _exitRequested;
    private bool _hotkeyRegistered;

    public ToggleForm(Display[] displays)
    {
        Text = "BT.2020 SDR";
        ClientSize = new Size(680, 340);
        MinimumSize = new Size(620, 320);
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
            _initialColorimetry[display] = display.DisplayDevice.CurrentColorData.Colorimetry;

        var bt2020Button = new Button
        {
            Text = "Enviar BT.2020 RGB",
            Dock = DockStyle.Fill,
            AutoSize = false,
            Font = new Font(Font.FontFamily, 10, FontStyle.Regular),
            Margin = new Padding(6)
        };
        bt2020Button.Click += (_, _) => RunForSelectedDisplay(display =>
        {
            SetColorimetry(display, ColorDataColorimetry.BT2020RGB);
            _status.Text = $"BT.2020 RGB aplicado a {display.Name}.";
        });

        var normalButton = new Button
        {
            Text = "Restaurar normal",
            Dock = DockStyle.Fill,
            AutoSize = false,
            Font = new Font(Font.FontFamily, 10, FontStyle.Regular),
            Margin = new Padding(6)
        };
        normalButton.Click += (_, _) => RunForSelectedDisplay(display =>
        {
            RestoreColorimetry(display);
            _status.Text = $"Colorimetría inicial restaurada en {display.Name}.";
        });

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            ColumnCount = 2,
            RowCount = 4
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var heading = new Label
        {
            Text = "Selecciona la pantalla NVIDIA:",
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

        _status.Text = "No cambia HDR. Al cerrar, restaura la colorimetría inicial.";
        _status.AutoSize = false;
        _status.Dock = DockStyle.Fill;
        _status.TextAlign = ContentAlignment.TopLeft;
        _status.Margin = new Padding(6, 12, 6, 3);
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
            Text = "BT.2020 SDR - Ctrl+Shift+Alt+B",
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
            _status.Text = $"No se pudo aplicar el cambio: {ex.Message}";
            _trayIcon.BalloonTipTitle = "Error al cambiar colorimetría";
            _trayIcon.BalloonTipText = ex.Message;
            _trayIcon.BalloonTipIcon = ToolTipIcon.Error;
            _trayIcon.ShowBalloonTip(5000);
        }
    }

    private void ToggleColorimetry(Display display)
    {
        if (_bt2020Active.Contains(display))
        {
            RestoreColorimetry(display);
            _status.Text = $"Colorimetría inicial restaurada en {display.Name}.";
        }
        else
        {
            SetColorimetry(display, ColorDataColorimetry.BT2020RGB);
            _status.Text = $"BT.2020 RGB aplicado a {display.Name}.";
        }

        _trayIcon.BalloonTipTitle = "BT.2020 SDR";
        _trayIcon.BalloonTipText = _status.Text;
        _trayIcon.BalloonTipIcon = ToolTipIcon.Info;
        _trayIcon.ShowBalloonTip(2000);
    }

    private void RestoreColorimetry(Display display)
    {
        SetColorimetry(display, _initialColorimetry[display]);
        _bt2020Active.Remove(display);
    }

    private void SetColorimetry(Display display, ColorDataColorimetry colorimetry)
    {
        var current = display.DisplayDevice.CurrentColorData;
        display.DisplayDevice.SetColorData(new ColorData(
            current.ColorFormat,
            colorimetry,
            current.DynamicRange,
            current.ColorDepth,
            current.SelectionPolicy,
            current.DesktopColorDepth));

        if (colorimetry == ColorDataColorimetry.BT2020RGB)
            _bt2020Active.Add(display);
        else
            _bt2020Active.Remove(display);
    }

    private void RestoreAll()
    {
        foreach (var display in _bt2020Active.ToArray())
        {
            try
            {
                RestoreColorimetry(display);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"No se pudo restaurar {display.Name}: {ex.Message}",
                    "BT.2020 SDR", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
