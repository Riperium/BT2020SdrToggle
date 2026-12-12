using NvAPIWrapper;
using NvAPIWrapper.Display;
using NvAPIWrapper.Native.Display;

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
    private readonly ComboBox _displays = new();
    private readonly Dictionary<Display, ColorDataColorimetry> _initialColorimetry = new();
    private readonly HashSet<Display> _changedDisplays = new();

    public ToggleForm(Display[] displays)
    {
        Text = "BT.2020 SDR";
        Width = 380;
        Height = 160;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        _displays.DropDownStyle = ComboBoxStyle.DropDownList;
        _displays.DisplayMember = nameof(Display.Name);
        _displays.Items.AddRange(displays);
        _displays.SelectedIndex = 0;
        _displays.SetBounds(12, 12, 340, 28);
        Controls.Add(_displays);

        foreach (var display in displays)
            _initialColorimetry[display] = display.DisplayDevice.CurrentColorData.Colorimetry;

        var bt2020Button = new Button { Text = "Enviar BT.2020 RGB", Left = 12, Top = 52, Width = 165 };
        bt2020Button.Click += (_, _) => RunForSelectedDisplay(
            display => SetColorimetry(display, ColorDataColorimetry.BT2020RGB));
        Controls.Add(bt2020Button);

        var normalButton = new Button { Text = "Restaurar normal", Left = 187, Top = 52, Width = 165 };
        normalButton.Click += (_, _) => RunForSelectedDisplay(RestoreColorimetry);
        Controls.Add(normalButton);

        Controls.Add(new Label
        {
            Text = "No cambia el modo HDR. Cierra la app para restaurar el valor inicial.",
            Left = 12,
            Top = 92,
            Width = 340,
            Height = 30
        });

        FormClosing += (_, _) =>
        {
            foreach (var display in _changedDisplays.ToArray())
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
        };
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
            MessageBox.Show(this, $"Error de NVAPI: {ex.Message}", "BT.2020 SDR",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RestoreColorimetry(Display display)
    {
        SetColorimetry(display, _initialColorimetry[display]);
        _changedDisplays.Remove(display);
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

        if (colorimetry == _initialColorimetry[display])
            _changedDisplays.Remove(display);
        else
            _changedDisplays.Add(display);
    }
}
