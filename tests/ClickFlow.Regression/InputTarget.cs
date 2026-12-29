using System.Drawing;

/// <summary>A manual target for smoke tests. Observes only events inside its own visible canvas.</summary>
internal static class InputTarget
{
    public static void Run()
    {
        var thread = new Thread(() =>
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            using var target = new Form
            {
                Text = "ClickFlow QA target",
                ClientSize = new Size(420, 280),
                StartPosition = FormStartPosition.Manual,
                Location = new Point(48, 180),
                BackColor = Color.FromArgb(232, 243, 255),
                KeyPreview = true
            };
            using var font = new Font("Segoe UI", 12);
            var down = 0;
            var up = 0;
            var held = false;
            var point = Point.Empty;
            target.Paint += (_, e) =>
            {
                var text = $"ClickFlow · QA\n\nMouse down / up    {down} / {up}\n" +
                    $"Last screen point    {point.X}, {point.Y}\nTest key A    {(held ? "down" : "up")}";
                TextRenderer.DrawText(e.Graphics, text, font, target.ClientRectangle,
                    Color.FromArgb(28, 55, 95), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            target.MouseDown += (_, e) =>
            {
                point = target.PointToScreen(e.Location);
                down++;
                target.Invalidate();
            };
            target.MouseUp += (_, _) => { up++; target.Invalidate(); };
            target.KeyDown += (_, e) => { if (e.KeyCode == Keys.A) { held = true; target.Invalidate(); } };
            target.KeyUp += (_, e) => { if (e.KeyCode == Keys.A) { held = false; target.Invalidate(); } };
            Application.Run(target);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
    }
}
