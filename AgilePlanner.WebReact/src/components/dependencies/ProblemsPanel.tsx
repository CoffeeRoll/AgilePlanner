import { useTranslation } from "react-i18next";
import { Box, Button, List, ListItem, ListItemIcon, ListItemText, Typography } from "@mui/material";
import ErrorOutlineIcon from "@mui/icons-material/ErrorOutlined";
import WarningAmberIcon from "@mui/icons-material/WarningAmber";
import type { DependencyCardDto, DependencyProblemDto } from "../../types";
import { problemKindLabel } from "../../dependencies/describe";

interface Props {
  problems: readonly DependencyProblemDto[];
  cards: ReadonlyMap<number, DependencyCardDto>;
  textOf: (problem: DependencyProblemDto) => string;
  onShow: (problem: DependencyProblemDto) => void;
}

/**
 * The problems beside the graph, errors first (Specs/DependencyGraph.md, "Problems"). Show selects
 * the problem's link and pans to it.
 */
export default function ProblemsPanel({ problems, cards, textOf, onShow }: Props) {
  const { t } = useTranslation();
  if (problems.length === 0) {
    return (
      <Typography variant="body2" sx={{ color: "text.secondary", p: 1 }}>
        {t("dependencies.problems.none")}
      </Typography>
    );
  }
  return (
    <Box sx={{ overflowY: "auto", height: "100%" }}>
      <List dense disablePadding aria-label={t("dependencies.problems.title")}>
        {problems.map((problem) => {
          const refs = problem.cardIds.map((id) => cards.get(id)?.ref ?? `#${id}`);
          return (
            <ListItem
              key={`${problem.kind}:${problem.linkIds.join(",")}`}
              disableGutters
              alignItems="flex-start"
              sx={{ mb: 0.5 }}
              data-problem-kind={problem.kind}
            >
              <ListItemIcon sx={{ minWidth: 28, mt: 0.5 }}>
                {problem.severity === "error" ? (
                  <ErrorOutlineIcon fontSize="small" color="error" />
                ) : (
                  <WarningAmberIcon fontSize="small" color="warning" />
                )}
              </ListItemIcon>
              <ListItemText
                primary={
                  <Typography variant="body2" sx={{ fontWeight: 600 }}>
                    {problemKindLabel(problem.kind)} · {refs.join(problem.kind === "loop" ? " -> " : " > ")}
                  </Typography>
                }
                secondary={
                  <>
                    <Typography component="span" variant="caption" sx={{ display: "block" }}>
                      {textOf(problem)}
                    </Typography>
                    <Button size="small" sx={{ px: 0, minWidth: 0 }} onClick={() => onShow(problem)}>
                      {t("dependencies.problems.show")}
                    </Button>
                  </>
                }
                slotProps={{ secondary: { component: "div" } }}
              />
            </ListItem>
          );
        })}
      </List>
    </Box>
  );
}
