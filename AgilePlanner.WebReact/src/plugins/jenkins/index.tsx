import { useState } from "react";
import { Button, Link as MuiLink, Snackbar, Tooltip } from "@mui/material";
import PlayArrowIcon from "@mui/icons-material/PlayArrow";
import {
  useGetEntityResourcesQuery,
  useGetResourceProvidersQuery,
  useRunPipelineMutation,
} from "@agileplanner/plugin-sdk";
import type { FrontendPluginFactory, PipelineSlotContext } from "@agileplanner/plugin-sdk";
import type { PipelineRunResultDto } from "@agileplanner/plugin-sdk";

/**
 * "Run" on a pipeline: triggers the Jenkins job linked in the pipeline's references. Enabled
 * once a jenkins job reference exists; hidden when the Jenkins plugin is off for the project.
 */
function RunPipelineAction({ pipeline, canEdit }: PipelineSlotContext) {
  const { data: providers = [] } = useGetResourceProvidersQuery(pipeline.projectId);
  const { data: references = [] } = useGetEntityResourcesQuery({ subject: "pipelines", id: pipeline.id });
  const [runPipeline, { isLoading: running }] = useRunPipelineMutation();
  const [result, setResult] = useState<PipelineRunResultDto | null>(null);

  if (!canEdit || !providers.some((p) => p.key === "jenkins")) {
    return null;
  }

  const job = references.find((r) => r.resource.provider === "jenkins" && r.resource.kind === "job");

  const run = () => {
    runPipeline(pipeline.id)
      .unwrap()
      .then(setResult)
      .catch((e: unknown) => {
        const data = (e as { data?: unknown })?.data;
        setResult({ started: false, message: typeof data === "string" ? data : "The run couldn't be triggered." });
      });
  };

  return (
    <>
      <Tooltip title={job ? `Trigger ${job.resource.title} on Jenkins` : "Link a Jenkins job in References first"}>
        <span>
          <Button
            size="small"
            variant="outlined"
            color="success"
            startIcon={<PlayArrowIcon />}
            disabled={!job || running}
            onClick={run}
          >
            {running ? "Starting…" : "Run"}
          </Button>
        </span>
      </Tooltip>

      <Snackbar
        open={result != null}
        autoHideDuration={6000}
        onClose={() => setResult(null)}
        anchorOrigin={{ vertical: "bottom", horizontal: "center" }}
        message={
          result && (
            <span>
              {result.message ?? (result.started ? "Build queued." : "The run couldn't be triggered.")}
              {result.url && (
                <>
                  {" — "}
                  <MuiLink href={result.url} target="_blank" rel="noopener" color="inherit" underline="always">
                    open Jenkins
                  </MuiLink>
                </>
              )}
            </span>
          )
        }
      />
    </>
  );
}

/** Decorates references resolved by the backend Jenkins provider plugin, and contributes the
 * "Run" action that triggers a pipeline's linked Jenkins job. */
const jenkinsPlugin: FrontendPluginFactory = () => ({
  key: "jenkins",
  chipColor: "warning",
  PipelineAction: RunPipelineAction,
});

export default jenkinsPlugin;
