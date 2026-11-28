window.teamFlowConfig = {
    apiBaseUrl: "/api/",
    hubUrl: "/hubs/board"
};
window.teamFlowInterop = {
    readConfig: () => window.teamFlowConfig,
    getOrigin: () => window.location.origin,
    downloadFile: (fileName, bytes) => {
        const blob = new Blob([Uint8Array.from(bytes)]);
        const url = URL.createObjectURL(blob);
        const link = document.createElement("a");
        link.href = url;
        link.download = fileName;
        document.body.appendChild(link);
        link.click();
        link.remove();
        URL.revokeObjectURL(url);
    }
};
