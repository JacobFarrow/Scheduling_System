// Saves a file sent from C# (as a stream) to the user's computer.
// Used by the Reports page's "Download Excel" button.
export async function downloadFile(fileName, streamReference) {
    const arrayBuffer = await streamReference.arrayBuffer();
    const blob = new Blob([arrayBuffer]);
    const url = URL.createObjectURL(blob);

    const link = document.createElement('a');
    link.href = url;
    link.download = fileName ?? 'download';
    document.body.appendChild(link);
    link.click();
    link.remove();

    URL.revokeObjectURL(url);
}
