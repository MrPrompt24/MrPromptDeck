using System;
using System.Drawing;
using System.Windows.Forms;

namespace MrPromptDock;

class EditForm : Form
{
    readonly Item it;
    readonly TextBox tName = new(), tPath = new(), tArgs = new(), tFolder = new(), tColor = new();

    public EditForm(Item item, bool isNew)
    {
        it = item;
        Text = isNew ? "Dodaj pozycję" : "Edytuj pozycję";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(560, 250);

        int y = 16;
        void Row(string label, TextBox tb, bool browse, Action pick = null)
        {
            Controls.Add(new Label { Text = label, Left = 14, Top = y + 4, Width = 130, AutoSize = false });
            tb.Left = 148; tb.Top = y; tb.Width = browse ? 340 : 396;
            Controls.Add(tb);
            if (browse)
            {
                var b = new Button { Text = "Wybierz…", Left = 492, Top = y - 1, Width = 62, Height = 27 };
                b.Click += (_, _) => pick?.Invoke();
                Controls.Add(b);
            }
            y += 38;
        }

        tName.Text = it.Name; tPath.Text = it.Path; tArgs.Text = it.Args; tFolder.Text = it.Folder; tColor.Text = it.Color;
        Row("Nazwa", tName, false);
        string pathLabel = it.Kind == "url" ? "Adres (https://…)" : it.Kind == "folder" ? "Folder" : "Plik / program";
        Row(pathLabel, tPath, it.Kind != "url", () =>
        {
            if (it.Kind == "folder")
            {
                using var d = new FolderBrowserDialog { SelectedPath = tPath.Text };
                if (d.ShowDialog(this) == DialogResult.OK) tPath.Text = d.SelectedPath;
            }
            else
            {
                using var d = new OpenFileDialog { Filter = "Programy i pliki|*.exe;*.bat;*.cmd;*.lnk|Wszystkie pliki|*.*" };
                if (d.ShowDialog(this) == DialogResult.OK) tPath.Text = d.FileName;
            }
        });
        if (it.Kind == "app" || it.Kind == "file")
        {
            Row("Argumenty (opcja)", tArgs, false);
            Row("Folder projektu", tFolder, true, () =>
            {
                using var d = new FolderBrowserDialog { SelectedPath = tFolder.Text };
                if (d.ShowDialog(this) == DialogResult.OK) tFolder.Text = d.SelectedPath;
            });
        }
        if (it.Kind == "folder") Row("Kolor (np. #e0a030)", tColor, false);

        var ok = new Button { Text = "Zapisz", Left = 380, Top = ClientSize.Height - 44, Width = 84, Height = 30, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Anuluj", Left = 470, Top = ClientSize.Height - 44, Width = 84, Height = 30, DialogResult = DialogResult.Cancel };
        ok.Click += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(tPath.Text))
            {
                MessageBox.Show(this, "Podaj ścieżkę lub adres.", Text);
                DialogResult = DialogResult.None; return;
            }
            it.Path = tPath.Text.Trim().Trim('"');
            it.Name = string.IsNullOrWhiteSpace(tName.Text) ? System.IO.Path.GetFileNameWithoutExtension(it.Path.TrimEnd('\\', '/')) : tName.Text.Trim();
            it.Args = tArgs.Text.Trim(); it.Folder = tFolder.Text.Trim().Trim('"'); it.Color = tColor.Text.Trim();
            if (it.Kind != "url" && it.Kind != "folder" && System.IO.Directory.Exists(it.Path)) it.Kind = "folder";
        };
        Controls.Add(ok); Controls.Add(cancel);
        AcceptButton = ok; CancelButton = cancel;
    }
}
