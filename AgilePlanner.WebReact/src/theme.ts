import { createTheme } from "@mui/material/styles";

const theme = createTheme({
  palette: {
    mode: "light",
    primary: { main: "#1b6ec2" },
    background: { default: "#f4f6f8" },
  },
  shape: { borderRadius: 8 },
  typography: {
    fontFamily: `"Segoe UI", Roboto, "Helvetica Neue", Arial, sans-serif`,
  },
});

export default theme;
