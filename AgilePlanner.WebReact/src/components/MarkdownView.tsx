import { useEffect, useId, useState } from "react";
import { Box, Typography } from "@mui/material";
import ReactMarkdown from "react-markdown";
import { useTranslation } from "react-i18next";import remarkGfm from "remark-gfm";
import remarkMath from "remark-math";
import rehypeKatex from "rehype-katex";
import "katex/dist/katex.min.css";
import { apiErrorMessage } from "../apiError";

/**
 * Renders a ```mermaid code block as a diagram. The mermaid library is heavy, so it is
 * loaded lazily on first use (Vite splits it into its own chunk); a broken diagram renders
 * its error and the source instead of failing the whole document.
 */
function MermaidDiagram({ code }: { code: string }) {
  const { t } = useTranslation();  const [svg, setSvg] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  // Mermaid needs an element id of its own for each diagram, and one that is a plain CSS
  // identifier: React's id carries punctuation, which is dropped.
  const id = `mermaid-${useId().replace(/[^a-zA-Z0-9_-]/g, "")}`;

  useEffect(() => {
    let cancelled = false;
    void (async () => {
      try {
        const mermaid = (await import("mermaid")).default;
        mermaid.initialize({ startOnLoad: false, securityLevel: "strict", theme: "neutral" });
        const { svg: rendered } = await mermaid.render(id, code);
        if (!cancelled) {
          setSvg(rendered);
          setError(null);
        }
      } catch (e) {
        // Mermaid can leave a failed render element behind; clean it up.
        document.getElementById(id)?.remove();
        if (!cancelled) {
          setError(apiErrorMessage(e, t("common.markdown.diagramFailed")));
        }
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [code, t, id]);

  if (error) {
    return (
      <Box sx={{ my: 1 }}>
        <Typography variant="caption" color="error" sx={{
          display: "block"
        }}>
          {t("common.markdown.diagramError", { error })}
        </Typography>
        <Box component="pre" sx={{ bgcolor: "board.cell", p: 1.5, borderRadius: 1, overflowX: "auto" }}>
          <code>{code}</code>
        </Box>
      </Box>
    );
  }
  if (!svg) {
    return (
      <Typography
        variant="caption"
        sx={{
          color: "text.secondary",
          display: "block",
          my: 1
        }}>{t("common.markdown.rendering")}
              </Typography>
    );
  }
  // The SVG comes from mermaid's own renderer (securityLevel "strict" sanitizes labels).
  return <Box sx={{ my: 1, overflowX: "auto" }} dangerouslySetInnerHTML={{ __html: svg }} />;
}

/**
 * The app's shared rich-text renderer: GitHub-flavored markdown (tables, task lists,
 * strikethrough) plus LaTeX math ($...$ / $$...$$ via KaTeX) and ```mermaid diagrams - used by
 * requirement docs, the inline wiki view, and task descriptions. Links open in a new tab so
 * reading flows aren't lost.
 */
export default function MarkdownView({ children }: { children: string }) {
  return (
    <Box
      sx={{
        fontFamily: (t) => t.typography.body2.fontFamily,
        fontSize: "0.9rem",
        lineHeight: 1.6,
        wordBreak: "break-word",
        "& h1, & h2, & h3, & h4": { mt: 2, mb: 1, lineHeight: 1.3 },
        "& h1": { fontSize: "1.4rem" },
        "& h2": { fontSize: "1.2rem" },
        "& h3": { fontSize: "1.05rem" },
        "& p": { my: 1 },
        "& ul, & ol": { my: 1, pl: 3 },
        "& li": { my: 0.25 },
        "& code": { bgcolor: "board.cell", px: 0.5, borderRadius: 0.5, fontSize: "0.85em" },
        "& pre": { bgcolor: "board.cell", p: 1.5, borderRadius: 1, overflowX: "auto" },
        "& pre code": { bgcolor: "transparent", p: 0 },
        "& blockquote": { borderLeft: 3, borderColor: "divider", color: "text.secondary", pl: 1.5, ml: 0, my: 1 },
        "& table": { borderCollapse: "collapse", my: 1 },
        "& th, & td": { border: 1, borderColor: "divider", px: 1, py: 0.5, textAlign: "left" },
        "& img": { maxWidth: "100%" },
        "& a": { color: "primary.main" },
        "& input[type=checkbox]": { mr: 0.75 },
        "& :first-of-type": { mt: 0 },
        // KaTeX display math can overflow narrow panes; scroll instead of clipping.
        "& .katex-display": { overflowX: "auto", overflowY: "hidden" },
      }}
    >
      <ReactMarkdown
        remarkPlugins={[remarkGfm, remarkMath]}
        rehypePlugins={[rehypeKatex]}
        components={{
          a: ({ href, children: linkChildren }) => (
            <a href={href} target="_blank" rel="noopener noreferrer">
              {linkChildren}
            </a>
          ),
          // ref is dropped rather than spread: react-markdown types it as React 19's
          // removed LegacyRef, which no longer assigns to a <code> element.
          code: ({ className, children: codeChildren, ref: _ref, ...props }) => {
            const language = /language-(\w+)/.exec(className ?? "")?.[1];
            if (language === "mermaid") {
              return <MermaidDiagram code={String(codeChildren).trim()} />;
            }
            return (
              <code className={className} {...props}>
                {codeChildren}
              </code>
            );
          },
        }}
      >
        {children}
      </ReactMarkdown>
    </Box>
  );
}
