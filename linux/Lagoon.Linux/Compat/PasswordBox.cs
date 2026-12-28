// WPF PasswordBox на Avalonia: TextBox с PasswordChar и свойством Password,
// чтобы код острова (замок, хранилище паролей, Wi-Fi) портировался как есть.
namespace System.Windows.Controls;

public class PasswordBox : Avalonia.Controls.TextBox
{
    public PasswordBox()
    {
        PasswordChar = '●';
        RevealPassword = false;
    }

    public string Password
    {
        get => Text ?? "";
        set => Text = value;
    }

    public event EventHandler? PasswordChanged;

    protected override void OnPropertyChanged(Avalonia.AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty)
            PasswordChanged?.Invoke(this, EventArgs.Empty);
    }
}
