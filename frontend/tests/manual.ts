export function manual() {
    const text = 'BT /F1 12 Tf 10 150 Td (<b>Sample limits</b>) Tj ET'
    const objects = [
        '<< /Type /Catalog /Pages 2 0 R >>',
        '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
        '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 200] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>',
        '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>',
        `<< /Length ${text.length} >>\nstream\n${text}\nendstream`,
    ]
    let pdf = '%PDF-1.4\n'
    let refs = 'xref\n0 6\n0000000000 65535 f \n'
    objects.forEach((obj, i) => {
        refs += String(pdf.length).padStart(10, '0') + ' 00000 n \n'
        pdf += `${i + 1} 0 obj\n${obj}\nendobj\n`
    })
    return Buffer.from(pdf + refs + 'trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n' + pdf.length + '\n%%EOF')
}
