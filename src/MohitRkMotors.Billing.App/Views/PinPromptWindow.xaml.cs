using System;
using System.Windows;
using System.Windows.Input;

namespace MohitRkMotors.Billing.App.Views
{
    public partial class PinPromptWindow : Window
    {
        private readonly Func<string, bool> _validator;

        public PinPromptWindow(Func<string, bool> validator)
        {
            _validator = validator ?? throw new ArgumentNullException(nameof(validator));
            InitializeComponent();
            Loaded += (s, e) => PinBox.Focus();
        }

        private void PinBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                AttemptUnlock();
        }

        private void Unlock_Click(object sender, RoutedEventArgs e) => AttemptUnlock();

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void AttemptUnlock()
        {
            if (_validator(PinBox.Password))
            {
                DialogResult = true;
                Close();
            }
            else
            {
                ErrorText.Text = "Incorrect PIN or password. Please try again.";
                PinBox.Clear();
                PinBox.Focus();
            }
        }
    }
}
