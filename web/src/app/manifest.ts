import type { MetadataRoute } from "next";

// Colours are the Pencil token --c-rail (dark theme), the app-mark background.
const BRAND_COLOR = "#09090b";

export default function manifest(): MetadataRoute.Manifest {
  return {
    name: "GENESIS 2.0",
    short_name: "GENESIS",
    description: "Platforma de generare și gestionare a orarelor universitare.",
    start_url: "/ro",
    scope: "/",
    display: "standalone",
    lang: "ro",
    theme_color: BRAND_COLOR,
    background_color: BRAND_COLOR,
    icons: [
      { src: "/icons/icon-192.png", sizes: "192x192", type: "image/png" },
      { src: "/icons/icon-512.png", sizes: "512x512", type: "image/png" },
      {
        src: "/icons/icon-maskable-512.png",
        sizes: "512x512",
        type: "image/png",
        purpose: "maskable",
      },
    ],
  };
}
