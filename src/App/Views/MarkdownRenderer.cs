using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Microsoft.Maui.Controls;

namespace ProjectLadder.App.Views;

/// <summary>把 Markdown 文本渲染为原生 MAUI 控件（标题/段落/列表/代码块/引用/分隔线），用于 App 内教程阅读。</summary>
public static class MarkdownRenderer
{
    public static VerticalStackLayout Render(string markdown, bool light)
    {
        var doc = Markdown.Parse(markdown);
        var panel = new VerticalStackLayout { Spacing = 10 };
        foreach (var block in doc) RenderBlock(block, panel, light, 0);
        return panel;
    }

    private static void RenderBlock(Block block, Layout parent, bool light, int depth)
    {
        var textColor = ThemeColors.Text(light);
        var muted = ThemeColors.Muted(light);
        switch (block)
        {
            case HeadingBlock heading:
            {
                var label = new Label
                {
                    FormattedText = BuildInline(heading.Inline, textColor, true),
                    FontSize = heading.Level switch { 1 => 21, 2 => 18, _ => 15 },
                    FontAttributes = FontAttributes.Bold,
                    Margin = new Thickness(0, depth == 0 && heading.Level <= 2 ? 8 : 4, 0, 2),
                };
                parent.Children.Add(label);
                break;
            }
            case ParagraphBlock para:
            {
                var label = new Label
                {
                    FormattedText = BuildInline(para.Inline, textColor, false),
                    FontSize = 14,
                    LineBreakMode = LineBreakMode.WordWrap,
                };
                parent.Children.Add(label);
                break;
            }
            case ListBlock list:
            {
                int idx = 1;
                foreach (var item in list)
                {
                    if (item is ListItemBlock li)
                    {
                        var bullet = new Label
                        {
                            Text = "•  ",
                            FontSize = 14, TextColor = ThemeColors.AccentText(light), FontAttributes = FontAttributes.Bold,
                            WidthRequest = 26,
                            VerticalOptions = LayoutOptions.Start,
                        };
                        idx++;
                        var inner = new VerticalStackLayout { Spacing = 4, Margin = new Thickness(0) };
                        foreach (var sub in li) RenderBlock(sub, inner, light, depth + 1);
                        var row = new Grid
                        {
                            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
                            Margin = new Thickness(0, 0, 0, 0),
                        };
                        row.Add(bullet);
                        row.Add(inner, 1);
                        parent.Children.Add(row);
                    }
                }
                break;
            }
            case QuoteBlock quote:
            {
                var inner = new VerticalStackLayout { Spacing = 6 };
                foreach (var sub in quote) RenderBlock(sub, inner, light, depth + 1);
                var box = new Border
                {
                    BackgroundColor = light ? Color.FromArgb("#F1F5F2") : Color.FromArgb("#232A2F"),
                    StrokeThickness = 0,
                    Padding = new Thickness(12, 8),
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle
                    {
                        CornerRadius = new CornerRadius(0, 10, 10, 0),
                    },
                    Content = inner,
                };
                parent.Children.Add(box);
                break;
            }
            case FencedCodeBlock code:
            {
                var raw = string.Join("\n", code.Lines.Lines.Select(l => l.ToString()));
                var label = new Label
                {
                    Text = raw,
                    FontFamily = "monospace",
                    FontSize = 12,
                    TextColor = light ? Color.FromArgb("#0A6B45") : ThemeColors.Brand,
                };
                var box = new Border
                {
                    BackgroundColor = light ? Color.FromArgb("#EEF2F0") : Color.FromArgb("#14181C"),
                    StrokeThickness = 0,
                    Padding = new Thickness(12, 10),
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                    Content = label,
                };
                parent.Children.Add(box);
                break;
            }
            case ThematicBreakBlock:
                parent.Children.Add(new BoxView { HeightRequest = 1, Color = ThemeColors.Border(light), Margin = new Thickness(0, 6) });
                break;
            default:
                if (block is ContainerBlock container)
                    foreach (var child in container) RenderBlock(child, parent, light, depth + 1);
                break;
        }
    }

    private static FormattedString BuildInline(ContainerInline? container, Color defaultColor, bool bold)
    {
        var fs = new FormattedString();
        if (container is null) return fs;
        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline lit:
                    fs.Spans.Add(new Span { Text = lit.Content.ToString(), TextColor = defaultColor, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None });
                    break;
                case EmphasisInline emp when emp.DelimiterChar == '`':
                    fs.Spans.Add(new Span
                    {
                        Text = string.Concat(emp.Descendants().OfType<LiteralInline>().Select(l => l.Content.ToString())),
                        TextColor = ThemeColors.AccentText(false),
                        FontFamily = "monospace",
                        FontSize = 13,
                    });
                    break;
                case EmphasisInline emp:
                    fs.Spans.Add(new Span
                    {
                        Text = string.Concat(emp.Descendants().OfType<LiteralInline>().Select(l => l.Content.ToString())),
                        TextColor = defaultColor,
                        FontAttributes = emp.DelimiterCount >= 2 ? FontAttributes.Bold : FontAttributes.Italic,
                    });
                    break;
                case LinkInline link:
                    fs.Spans.Add(new Span
                    {
                        Text = string.Concat(link.Descendants().OfType<LiteralInline>().Select(l => l.Content.ToString())) is { Length: > 0 } t ? t : link.Url,
                        TextColor = ThemeColors.AccentText(false),
                    });
                    fs.Spans.Add(new Span { Text = $" ({link.Url})", TextColor = defaultColor, FontSize = 11 });
                    break;
                case LineBreakInline:
                    fs.Spans.Add(new Span { Text = "\n", TextColor = defaultColor });
                    break;
                case ContainerInline ci:
                    fs.Spans.Add(new Span { Text = string.Concat(ci.Descendants().OfType<LiteralInline>().Select(l => l.Content.ToString())), TextColor = defaultColor });
                    break;
                default:
                    fs.Spans.Add(new Span { Text = inline.ToString() ?? string.Empty, TextColor = defaultColor });
                    break;
            }
        }
        return fs;
    }
}
