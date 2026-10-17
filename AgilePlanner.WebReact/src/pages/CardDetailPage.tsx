import { useEffect } from "react";
import { Link as RouterLink, useNavigate, useParams } from "react-router-dom";
import { Alert, Box, Button, Stack, Typography } from "@mui/material";
import ArrowBackIcon from "@mui/icons-material/ArrowBack";
import { useTranslation } from "react-i18next";
import { useGetCardByRefQuery, useGetCardQuery, useGetProjectQuery } from "../store/api";
import { cardPath } from "../labels";
import CardEditorDialog from "../components/CardEditorDialog";

/**
 * The full task editor as a page: every field the compact modal hides - time tracking,
 * priority, color, plugin fields, linked work, references - with room to breathe, and a
 * stable URL so any card is linkable. Accepts both the human-readable ref
 * (/cards/LAND-1) and the raw id (/cards/137); id URLs canonicalize to the ref.
 */
export default function CardDetailPage() {
  const raw = useParams().cardRef ?? "";
  const navigate = useNavigate();
  const { t } = useTranslation();

  const numeric = /^\d+$/.test(raw);
  const byId = useGetCardQuery(Number(raw), { skip: !numeric });
  const byRef = useGetCardByRefQuery(raw, { skip: numeric || raw.length === 0 });
  const { data: card, isLoading, isError } = numeric ? byId : byRef;

  const { data: project } = useGetProjectQuery(card?.projectId ?? 0, { skip: !card });

  // Canonicalize id URLs to the readable ref once the card is known.
  useEffect(() => {
    if (numeric && card && cardPath(card) !== `/cards/${raw}`) {
      navigate(cardPath(card), { replace: true });
    }
  }, [numeric, card, raw, navigate]);

  if (isError) {
    return <Alert severity="warning">{t("cards.detail.notFound")}</Alert>;
  }
  if (isLoading || !card) {
    return (
      <Typography sx={{
        color: "text.secondary"
      }}>{t("common.loading")}</Typography>
    );
  }

  return (
    <Box sx={{ maxWidth: 1100 }}>
      <Stack
        direction="row"
        spacing={1}
        sx={{
          alignItems: "center",
          mb: 2
        }}>
        <Button size="small" startIcon={<ArrowBackIcon />} onClick={() => navigate(-1)}>
          {t("common.back")}
        </Button>
        {project && (
          <Button size="small" component={RouterLink} to={`/projects/${project.id}`}>
            {project.key} · {project.name}
          </Button>
        )}
      </Stack>

      <CardEditorDialog card={card} embedded variant="full" onClose={() => navigate(-1)} />
    </Box>
  );
}
