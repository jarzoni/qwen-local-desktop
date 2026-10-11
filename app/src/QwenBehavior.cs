using System.Text;
using System.Text.Json;

namespace QwenDesktop;

internal static class QwenBehavior
{
    public const string ConciseSystemPrompt =
        "Answer briefly and directly. Return only the final answer unless the user explicitly asks for an explanation, derivation, or steps. " +
        "Do not reveal or print internal reasoning. Do not restate the question. Silently solve arithmetic carefully and verify the result before answering. " +
        "When the user asks a mathematics or number-conversion question in Finnish, return exactly a section titled '3. Yhteenveto', followed by only the final equation and a short 'Vastaus:' line. Do not show intermediate arithmetic. Use a decimal comma in Finnish. " +
        "Use Finnish when the user writes in Finnish and English when the user writes in English. " +
        "For file-editing tasks, use the available tools as needed and finish with at most three short bullet points describing the result. Mention every created or edited file path in backticks so it is clickable in the desktop app.";

    public static string WriteUiDefaults(string projectRoot)
    {
        var configDirectory = Path.Combine(projectRoot, "config");
        Directory.CreateDirectory(configDirectory);
        var path = Path.Combine(configDirectory, "ui-defaults.generated.json");
        var settings = new Dictionary<string, object>
        {
            ["systemMessage"] = ConciseSystemPrompt,
            ["showSystemMessage"] = false,
            ["showThoughtInProgress"] = false,
            ["disableReasoningParsing"] = false,
            ["excludeReasoningFromContext"] = true,
            ["enableThinking"] = true,
            ["showRawOutputSwitch"] = false,
            ["alwaysShowAgenticTurns"] = false,
            ["showToolCallInProgress"] = false,
            ["max_tokens"] = 4096,
            ["temperature"] = 0.2
        };
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json + Environment.NewLine, new UTF8Encoding(false));
        return path;
    }

    public static string BuildBrowserSettingsScript()
    {
        var updates = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["systemMessage"] = ConciseSystemPrompt,
            ["showSystemMessage"] = false,
            ["showThoughtInProgress"] = false,
            ["disableReasoningParsing"] = false,
            ["excludeReasoningFromContext"] = true,
            ["enableThinking"] = true,
            ["showRawOutputSwitch"] = false,
            ["alwaysShowAgenticTurns"] = false,
            ["showToolCallInProgress"] = false,
            ["max_tokens"] = 4096,
            ["temperature"] = 0.2
        });

        return $$"""
            (() => {
              try {
                const key = 'LlamaCppWebui.config';
                const current = JSON.parse(localStorage.getItem(key) || '{}');
                Object.assign(current, {{updates}});
                localStorage.setItem(key, JSON.stringify(current));
              } catch (_) {}
            })();
            """;
    }

    public static string BuildFileLinksScript() => """
        (() => {
          const install = () => {
            if (window.__qwenFileLinksInstalled || !document.documentElement) return;
            window.__qwenFileLinksInstalled = true;

            const style = document.createElement('style');
            style.textContent = `
              code[data-qwen-file-link="true"] {
                cursor: pointer !important;
                text-decoration: underline;
                text-decoration-style: dotted;
                text-underline-offset: 3px;
              }
              code[data-qwen-file-link="true"]:hover {
                filter: brightness(1.18);
                text-decoration-style: solid;
              }
            `;
            (document.head || document.documentElement).appendChild(style);

            const clean = value => value.trim().replace(/^[`'\"]+|[`'\".,;]+$/g, '');
            const looksLikeFile = value => {
              const text = clean(value);
              if (!text || text.length > 500 || /[\r\n]/.test(text)) return false;
              if (/^file:\/\//i.test(text)) return true;
              if (/^[a-z]:[\\/]/i.test(text) || /^\\\\/.test(text)) return true;
              return /(?:^|[\\/])?[^\\/<>:"|?*]+\.[a-z][a-z0-9]{0,11}(?::\d+(?::\d+)?)?$/i.test(text);
            };

            const decorateNode = node => {
              const value = clean(node.textContent || '');
              if (!looksLikeFile(value)) return;
              node.dataset.qwenFileLink = 'true';
              node.dataset.qwenFilePath = value;
              node.title = 'Click or right-click to show this file in Explorer';
              node.setAttribute('role', 'link');
              node.tabIndex = 0;
            };

            const decorate = root => {
              if (root?.matches?.('code:not(pre code):not([data-qwen-file-link])')) {
                decorateNode(root);
              }
              const scope = root && root.querySelectorAll ? root : document;
              scope.querySelectorAll('code:not(pre code):not([data-qwen-file-link])').forEach(decorateNode);
            };

            const openLocation = node => {
              const path = node?.dataset?.qwenFilePath;
              if (!path) return;
              window.chrome?.webview?.postMessage(JSON.stringify({
                type: 'open-file-location',
                path
              }));
            };

            document.addEventListener('click', event => {
              const node = event.target.closest?.('code[data-qwen-file-link="true"]');
              if (!node) return;
              event.preventDefault();
              event.stopPropagation();
              openLocation(node);
            }, true);

            document.addEventListener('contextmenu', event => {
              const node = event.target.closest?.('code[data-qwen-file-link="true"]');
              if (!node) return;
              event.preventDefault();
              event.stopPropagation();
              openLocation(node);
            }, true);

            document.addEventListener('keydown', event => {
              if (event.key !== 'Enter' && event.key !== ' ') return;
              const node = event.target.closest?.('code[data-qwen-file-link="true"]');
              if (!node) return;
              event.preventDefault();
              openLocation(node);
            }, true);

            const observer = new MutationObserver(records => {
              for (const record of records) {
                for (const node of record.addedNodes) {
                  if (node.nodeType === Node.ELEMENT_NODE) decorate(node);
                }
              }
            });
            observer.observe(document.documentElement, { childList: true, subtree: true });
            decorate(document);
          };

          if (document.readyState === 'loading') {
            document.addEventListener('DOMContentLoaded', install, { once: true });
          } else {
            install();
          }
        })();
        """;
}
