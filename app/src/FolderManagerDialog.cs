namespace QwenDesktop;

internal sealed class FolderManagerDialog : Form
{
    private readonly ListBox _folders = new();

    public FolderManagerDialog(IEnumerable<string> folders)
    {
        Text = "Folders Qwen can edit";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(760, 410);
        MinimumSize = new Size(620, 330);
        BackColor = Color.FromArgb(245, 246, 248);
        Font = new Font("Segoe UI", 10F);

        var heading = new Label
        {
            AutoSize = true,
            Text = "Qwen can read and change everything inside these folders:",
            Font = new Font(Font, FontStyle.Bold),
            Location = new Point(18, 18)
        };

        var explanation = new Label
        {
            AutoSize = true,
            Text = "Removing a folder only revokes access; it never deletes the folder or its contents.",
            ForeColor = Color.FromArgb(82, 82, 91),
            Location = new Point(18, 47)
        };

        _folders.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        _folders.Location = new Point(18, 78);
        _folders.Size = new Size(724, 245);
        _folders.HorizontalScrollbar = true;
        foreach (var folder in folders)
        {
            _folders.Items.Add(folder);
        }

        var addButton = MakeButton("Add folder", new Point(18, 338));
        addButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        addButton.Click += (_, _) => AddFolder();

        var removeButton = MakeButton("Remove access", new Point(132, 338));
        removeButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        removeButton.Click += (_, _) => RemoveSelected();

        var saveButton = MakeButton("Save", new Point(632, 338));
        saveButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        saveButton.DialogResult = DialogResult.OK;

        var cancelButton = MakeButton("Cancel", new Point(522, 338));
        cancelButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        cancelButton.DialogResult = DialogResult.Cancel;

        AcceptButton = saveButton;
        CancelButton = cancelButton;
        Controls.AddRange([heading, explanation, _folders, addButton, removeButton, saveButton, cancelButton]);
    }

    public IReadOnlyList<string> Folders => _folders.Items.Cast<string>().ToList();

    private void AddFolder()
    {
        using var picker = new FolderBrowserDialog
        {
            Description = "Choose a folder Qwen may read and edit",
            ShowNewFolderButton = true,
            UseDescriptionForTitle = true
        };
        if (picker.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var selected = WorkspaceConfig.ValidateFolder(picker.SelectedPath);
            if (!_folders.Items.Cast<string>().Any(folder =>
                    string.Equals(Path.GetFullPath(folder), selected, StringComparison.OrdinalIgnoreCase)))
            {
                _folders.Items.Add(selected);
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Cannot add folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void RemoveSelected()
    {
        if (_folders.SelectedIndex >= 0)
        {
            _folders.Items.RemoveAt(_folders.SelectedIndex);
        }
    }

    private static Button MakeButton(string text, Point location) => new()
    {
        Text = text,
        Location = location,
        Size = new Size(100, 34),
        FlatStyle = FlatStyle.System
    };
}
