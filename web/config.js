/**
 * Central release & link configuration for robocopyui.sanchez.ph.
 * Update Microsoft Store URL, direct download URL, version, or SHA-256 here
 * and all pages (Landing, Download, Privacy, Terms) update automatically.
 */
window.ROBOCOPYUI_CONFIG = {
  appName: "RoboCopyUI",
  version: "1.0.2",
  releaseDate: "December 2026",
  developerName: "Alfredo Sanchez Jr",
  developerHandle: "@tildemark",
  contactEmail: "tildemark@gmail.com",
  siteUrl: "https://robocopyui.sanchez.ph",
  githubUrl: "https://github.com/tildemark/robocopyui",

  // Replace with your exact Microsoft Store product URL once published:
  // e.g. "https://apps.microsoft.com/detail/9NXXXXXXXXXX"
  microsoftStoreUrl: "https://apps.microsoft.com/search?query=RoboCopyUI",

  // Direct standalone win-x64 executable download URL (GitHub Releases)
  directDownloadUrl: "https://github.com/tildemark/robocopyui/releases/latest/download/RoboCopyUI.exe",
  allReleasesUrl: "https://github.com/tildemark/robocopyui/releases",

  // SHA-256 checksum for the direct download binary (updated by scripts/build-release.ps1)
  directDownloadSha256: "7D3834E8A89218AC17896299F114FDCD86137DAB9B4A6D4C8C009639B1F9BD8E",
  directDownloadSize: "68.9 MB (Self-contained .exe, no .NET install required)",
  minimumOs: "Windows 10 (1809+) or Windows 11 (64-bit)"
};
