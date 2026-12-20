using NvAPIWrapper;
using NvAPIWrapper.Display;
using Microsoft.Win32;
using System.Globalization;
using System.Runtime.InteropServices;

namespace BT2020SdrToggle;

internal static class Program
{
    internal const string PendingColorimetryKey = @"Software\BT2020SdrToggle\PendingColorimetry";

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

            var recoveryMessages = RecoverPendingColorimetry(displays);
            Application.Run(new ToggleForm(displays, recoveryMessages));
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

    private static List<string> RecoverPendingColorimetry(Display[] displays)
    {
        var messages = new List<string>();
        using var key = Registry.CurrentUser.OpenSubKey(PendingColorimetryKey, writable: true);
        if (key == null)
            return messages;

        foreach (var displayName in key.GetValueNames())
        {
            var display = displays.FirstOrDefault(item =>
                string.Equals(item.Name, displayName, StringComparison.OrdinalIgnoreCase));
            if (display == null)
                continue;

            var rawValue = key.GetValue(displayName) as string;
            if (!TryParsePreviousColorimetry(rawValue, out var previous))
            {
                key.DeleteValue(displayName, throwOnMissingValue: false);
                messages.Add($"Se descartó un registro de restauración inválido para {display.Name}.");
                continue;
            }

            var frame = NativeInfoFrameApi.GetOverride(display);

            if (ToggleForm.IsBt2020(frame))
            {
                NativeInfoFrameApi.SetOverride(
                    display,
                    ToggleForm.WithColorimetry(frame, previous.Colorimetry, previous.ExtendedColorimetry));
                messages.Add($"Se restauró el AVI InfoFrame pendiente de {display.Name}.");
            }

            key.DeleteValue(displayName, throwOnMissingValue: false);
        }

        return messages;
    }

    private static bool TryParsePreviousColorimetry(string? value, out PreviousColorimetry previous)
    {
        previous = default;
        var parts = value?.Split('.');
        if (parts is not { Length: 2 } ||
            !uint.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var colorimetry) ||
            !uint.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var extended) ||
            colorimetry > 7 || extended > 15)
        {
            return false;
        }

        previous = new PreviousColorimetry(colorimetry, extended);
        return true;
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
    private const uint Bt2020Colorimetry = 3;
    private const uint Bt2020ExtendedColorimetry = 6;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly ComboBox _displays = new();
    private readonly Label _status = new();
    private readonly NotifyIcon _trayIcon;
    private readonly Dictionary<Display, PreviousColorimetry> _ownedColorimetry = new();
    private readonly HashSet<Display> _bt2020Active = new();
    private bool _exitRequested;
    private bool _hotkeyRegistered;

    public ToggleForm(Display[] displays, IReadOnlyList<string> recoveryMessages)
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

        _status.Text = recoveryMessages.Count > 0
            ? string.Join(Environment.NewLine, recoveryMessages)
            : "Atajo: Ctrl+Shift+Alt+B alterna BT.2020 y el AVI InfoFrame inicial.\r\nNo modifica ColorData ni HDR.";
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
        var frame = NativeInfoFrameApi.GetOverride(display);

        if (IsBt2020(frame))
        {
            _status.Text = $"El override de {display.Name} ya está en BT.2020; no se modificó porque puede pertenecer a otra aplicación.";
            return;
        }

        var previous = new PreviousColorimetry(
            (frame.VideoWord >> 16) & 0x7,
            (frame.VideoWord >> 19) & 0xF);
        SavePendingColorimetry(display.Name, previous);
        try
        {
            NativeInfoFrameApi.SetOverride(
                display,
                WithColorimetry(frame, Bt2020Colorimetry, Bt2020ExtendedColorimetry));
        }
        catch (Exception setException)
        {
            try
            {
                ClearPendingColorimetry(display.Name);
            }
            catch (Exception clearException)
            {
                throw new AggregateException(
                    "Falló el cambio a BT.2020 y tampoco se pudo limpiar el registro de recuperación.",
                    setException,
                    clearException);
            }

            throw;
        }

        _ownedColorimetry[display] = previous;
        _bt2020Active.Add(display);
        _status.Text = $"Flag BT.2020 enviado mediante NvAPI_Disp_InfoFrameControl a {display.Name}.";
    }

    private void RestoreInitialFrame(Display display)
    {
        if (!_ownedColorimetry.TryGetValue(display, out var previous))
        {
            _status.Text = $"No hay un override BT.2020 de esta app para restaurar en {display.Name}.";
            return;
        }

        var current = NativeInfoFrameApi.GetOverride(display);

        if (IsBt2020(current))
        {
            NativeInfoFrameApi.SetOverride(
                display,
                WithColorimetry(current, previous.Colorimetry, previous.ExtendedColorimetry));
        }

        ClearPendingColorimetry(display.Name);
        _ownedColorimetry.Remove(display);
        _bt2020Active.Remove(display);
    }

    internal static bool IsBt2020(NativeInfoFrame frame)
    {
        return ((frame.VideoWord >> 16) & 0x7) == Bt2020Colorimetry &&
               ((frame.VideoWord >> 19) & 0xF) == Bt2020ExtendedColorimetry;
    }

    internal static NativeInfoFrame WithColorimetry(
        NativeInfoFrame frame,
        uint colorimetry,
        uint extendedColorimetry)
    {
        const uint colorimetryMask = 0x7u << 16;
        const uint extendedColorimetryMask = 0xFu << 19;
        frame.VideoWord = (frame.VideoWord & ~(colorimetryMask | extendedColorimetryMask)) |
                          ((colorimetry & 0x7) << 16) |
                          ((extendedColorimetry & 0xF) << 19);
        return frame;
    }

    private static void SavePendingColorimetry(string displayName, PreviousColorimetry previous)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Program.PendingColorimetryKey, writable: true)
            ?? throw new InvalidOperationException("No se pudo crear el registro de recuperación.");
        var value = $"{(uint)previous.Colorimetry}.{(uint)previous.ExtendedColorimetry}";
        key.SetValue(displayName, value, RegistryValueKind.String);
    }

    private static void ClearPendingColorimetry(string displayName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Program.PendingColorimetryKey, writable: true);
        key?.DeleteValue(displayName, throwOnMissingValue: false);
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

}

internal readonly record struct PreviousColorimetry(
    uint Colorimetry,
    uint ExtendedColorimetry);

[StructLayout(LayoutKind.Sequential, Pack = 8)]
internal struct NativeInfoFrame
{
    internal uint Version;
    internal ushort Size;
    internal byte Command;
    internal byte Type;
    internal uint VideoWord;
    internal uint VideoWord1;
    internal uint TopBar;
    internal uint BottomBar;
    internal uint LeftBar;
    internal uint RightBar;
}

internal static class NativeInfoFrameApi
{
    private const uint InfoFrameControlId = 0x6067AF3F;
    private const uint GetDisplayIdByNameId = 0xAE457190;
    private const byte GetOverrideCommand = 4;
    private const byte SetOverrideCommand = 5;
    private const byte AuxiliaryVideoInformationType = 2;

    [DllImport("nvapi64", EntryPoint = "nvapi_QueryInterface", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr QueryInterface(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int GetDisplayIdByNameDelegate(
        [MarshalAs(UnmanagedType.LPStr)] string displayName,
        out uint displayId);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int InfoFrameControlDelegate(uint displayId, ref NativeInfoFrame infoFrame);

    private static readonly GetDisplayIdByNameDelegate GetDisplayIdByName =
        GetFunction<GetDisplayIdByNameDelegate>(GetDisplayIdByNameId);
    private static readonly InfoFrameControlDelegate InfoFrameControl =
        GetFunction<InfoFrameControlDelegate>(InfoFrameControlId);

    static NativeInfoFrameApi()
    {
        if (Marshal.SizeOf<NativeInfoFrame>() != 32 ||
            Marshal.OffsetOf<NativeInfoFrame>(nameof(NativeInfoFrame.VideoWord)).ToInt32() != 8)
        {
            throw new InvalidOperationException("La estructura NVAPI del AVI InfoFrame no tiene el layout esperado.");
        }
    }

    internal static NativeInfoFrame GetOverride(Display display)
    {
        var displayId = GetDisplayId(display);
        var infoFrame = new NativeInfoFrame
        {
            Version = (uint)Marshal.SizeOf<NativeInfoFrame>() | (1u << 16),
            Size = (ushort)Marshal.SizeOf<NativeInfoFrame>(),
            Command = GetOverrideCommand,
            Type = AuxiliaryVideoInformationType
        };
        CheckStatus(InfoFrameControl(displayId, ref infoFrame), "GetOverride");
        return infoFrame;
    }

    internal static void SetOverride(Display display, NativeInfoFrame infoFrame)
    {
        var displayId = GetDisplayId(display);
        infoFrame.Command = SetOverrideCommand;
        CheckStatus(InfoFrameControl(displayId, ref infoFrame), "SetOverride");
    }

    private static uint GetDisplayId(Display display)
    {
        CheckStatus(GetDisplayIdByName(display.Name, out var displayId), "GetDisplayIdByDisplayName");
        return displayId;
    }

    private static T GetFunction<T>(uint id) where T : Delegate
    {
        var address = QueryInterface(id);
        if (address == IntPtr.Zero)
            throw new InvalidOperationException($"NVAPI interface 0x{id:X8} is unavailable.");

        return Marshal.GetDelegateForFunctionPointer<T>(address);
    }

    private static void CheckStatus(int status, string operation)
    {
        if (status != 0)
            throw new InvalidOperationException($"NVAPI {operation} failed with status {status}.");
    }
}
