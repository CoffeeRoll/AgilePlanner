import { useState } from "react";
import {
  Alert,
  Button,
  Card,
  CardContent,
  CardHeader,
  IconButton,
  List,
  ListItem,
  ListItemText,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutlined";
import LockIcon from "@mui/icons-material/Lock";
import { useAddLinkTypeMutation, useDeleteLinkTypeMutation, useGetLinkTypesQuery } from "../store/api";

/** Application-level card-link relations: undeletable built-ins plus custom types. */
export default function LinkTypesSettings() {
  const { data: linkTypes = [] } = useGetLinkTypesQuery();
  const [addLinkType] = useAddLinkTypeMutation();
  const [deleteLinkType] = useDeleteLinkTypeMutation();

  const [forward, setForward] = useState("");
  const [reverse, setReverse] = useState("");
  const [error, setError] = useState<string | null>(null);

  const run = async (fn: () => Promise<unknown>) => {
    setError(null);
    try {
      await fn();
    } catch (e) {
      setError(e instanceof Error ? e.message : "Something went wrong.");
    }
  };

  const add = () =>
    run(async () => {
      if (!forward.trim()) return;
      await addLinkType({ forwardLabel: forward.trim(), reverseLabel: reverse.trim() || forward.trim() }).unwrap();
      setForward("");
      setReverse("");
    });

  return (
    <Card>
      <CardHeader
        title="Task link types"
        subheader="Relations available when linking work items, across all projects"
      />
      <CardContent>
        {error && (
          <Alert severity="error" sx={{ mb: 2 }} onClose={() => setError(null)}>
            {error}
          </Alert>
        )}

        <List dense>
          {linkTypes.map((lt) => (
            <ListItem
              key={lt.id}
              disableGutters
              secondaryAction={
                lt.isBuiltIn ? (
                  <LockIcon fontSize="small" color="disabled" titleAccess="Built-in — cannot be deleted" />
                ) : (
                  <IconButton edge="end" onClick={() => run(() => deleteLinkType(lt.id).unwrap())}>
                    <DeleteOutlineIcon />
                  </IconButton>
                )
              }
            >
              <ListItemText
                primary={`${lt.forwardLabel}${lt.reverseLabel !== lt.forwardLabel ? ` / ${lt.reverseLabel}` : ""}`}
                secondary={lt.isBuiltIn ? "Built-in" : "Custom"}
              />
            </ListItem>
          ))}
        </List>

        <Typography variant="subtitle2" sx={{ mt: 1 }}>
          Add a link type
        </Typography>
        <Stack direction={{ xs: "column", sm: "row" }} spacing={1} sx={{
          mt: 1
        }}>
          <TextField
            size="small"
            label="Forward label"
            placeholder="e.g. Duplicates"
            value={forward}
            onChange={(e) => setForward(e.target.value)}
            sx={{ flex: 1 }}
          />
          <TextField
            size="small"
            label="Reverse label"
            placeholder="e.g. Is duplicated by"
            value={reverse}
            onChange={(e) => setReverse(e.target.value)}
            sx={{ flex: 1 }}
          />
          <Button variant="contained" disabled={!forward.trim()} onClick={add}>
            Add
          </Button>
        </Stack>
        <Typography
          variant="caption"
          sx={{
            color: "text.secondary",
            display: "block",
            mt: 1
          }}>
          Leave the reverse label empty for symmetric relations (like "Relates to").
        </Typography>
      </CardContent>
    </Card>
  );
}
