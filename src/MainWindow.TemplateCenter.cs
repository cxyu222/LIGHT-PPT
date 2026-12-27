using System.Windows;

namespace LightPPT
{
    public partial class MainWindow
    {
        private void OpenTemplateCenter()
        {
            CommitPendingEdits();
            if (!ConfirmSaveChanges()) return;

            TemplateCenterWindow dialog = new TemplateCenterWindow();
            dialog.Owner = this;
            if (dialog.ShowDialog() == true && dialog.Result != null)
            {
                ResetDocument(dialog.Result, null);
            }
        }
    }
}
