import { useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { Alert, Box, Button, Typography } from "@mui/material";
import ArrowBackIcon from "@mui/icons-material/ArrowBack";
import { useDeleteTestPlanMutation, useGetProjectQuery, useGetTestPlanQuery } from "../store/api";
import { canEditProject } from "../permissions";
import TestPlanEditor from "../components/TestPlanEditor";

/** One test plan on its own route - the editor (read-only for observers). Reached from the
 * Browse page (a card / Edit) and after creating a plan. */
export default function TestPlanEditorPage() {
  const projectId = Number(useParams().projectId);
  const planId = Number(useParams().planId);
  const navigate = useNavigate();

  const { data: project } = useGetProjectQuery(projectId);
  const { data: plan, isLoading } = useGetTestPlanQuery(planId, { skip: !planId });
  const [deleteTestPlan] = useDeleteTestPlanMutation();

  const [error, setError] = useState<string | null>(null);
  const fail = (e: unknown) => setError(e instanceof Error ? e.message : "Something went wrong.");
  const canEdit = canEditProject(project);
  const backToPlans = () => navigate(`/projects/${projectId}/testplans`);

  if (!project) return (
    <Typography sx={{
      color: "text.secondary"
    }}>Loading...</Typography>
  );

  return (
    <Box>
      <Button size="small" startIcon={<ArrowBackIcon />} onClick={backToPlans} sx={{ mb: 1 }}>
        Test plans
      </Button>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
          {error}
        </Alert>
      )}

      {isLoading || !plan ? (
        <Typography sx={{
          color: "text.secondary"
        }}>{isLoading ? "Loading..." : "Test plan not found."}</Typography>
      ) : (
        <TestPlanEditor
          plan={plan}
          projectId={projectId}
          canEdit={canEdit}
          onError={fail}
          onDelete={() => {
            deleteTestPlan(plan.id).unwrap().then(backToPlans).catch(fail);
          }}
        />
      )}
    </Box>
  );
}
