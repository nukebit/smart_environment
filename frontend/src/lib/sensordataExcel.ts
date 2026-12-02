import ExcelJS from 'exceljs';

export type SensorExcelRow = {
  room: string;
  timestamp: Date;
  value: number;
  status: 'te-hoog' | 'te-laag' | 'optimaal';
  statusText: string;
};

type ExportOptions = {
  room: string;
  sensorId: string;
  sensorName: string;
  unit: string;
  periodId: string;
  periodLabel: string;
  minLimit: number;
  maxLimit: number;
  rows: SensorExcelRow[];
};

/**
 * Genereert een opgemaakt Excel-bestand (.xlsx) met bevroren koppen, kleurcodering en AutoFilters.
 */
export async function exportSensordataToExcel({
  room,
  sensorId,
  sensorName,
  unit,
  periodId,
  periodLabel,
  minLimit,
  maxLimit,
  rows,
}: ExportOptions): Promise<void> {
  if (rows.length === 0) return;

  const workbook = new ExcelJS.Workbook();
  workbook.creator = 'Smart Environment';
  workbook.created = new Date();

  const sheet = workbook.addWorksheet('Sensordata', {
    views: [{ state: 'frozen', ySplit: 4 }],
  });

  // 1. Titel & metadata bovenaan
  sheet.mergeCells('A1:E1');
  const titleCell = sheet.getCell('A1');
  titleCell.value = `Smart Environment – ${sensorName} (${room})`;
  titleCell.font = { name: 'Calibri', size: 15, bold: true, color: { argb: 'FF065F46' } };
  titleCell.alignment = { vertical: 'middle' };
  sheet.getRow(1).height = 26;

  sheet.mergeCells('A2:E2');
  const metaCell = sheet.getCell('A2');
  metaCell.value = `Periode: ${periodLabel}   |   Ingestelde grenzen: ${minLimit} – ${maxLimit} ${unit}   |   Aantal metingen: ${rows.length}`;
  metaCell.font = { name: 'Calibri', size: 10, color: { argb: 'FF475569' } };
  metaCell.alignment = { vertical: 'middle' };
  sheet.getRow(2).height = 18;
  sheet.getRow(3).height = 8;

  // 2. Tabelkoppen (rij 4) + Excel AutoFilter op alle kolommen
  const headerRow = sheet.getRow(4);
  headerRow.values = ['Lokaal', 'Datum', 'Tijd', `${sensorName} (${unit})`, 'Status'];
  headerRow.height = 24;
  headerRow.eachCell(cell => {
    cell.font = { name: 'Calibri', size: 11, bold: true, color: { argb: 'FFFFFFFF' } };
    cell.fill = { type: 'pattern', pattern: 'solid', fgColor: { argb: 'FF0F172A' } };
    cell.alignment = { vertical: 'middle', horizontal: 'left' };
  });

  // 3. Meetrijen (vanaf rij 5)
  rows.forEach((item, index) => {
    const row = sheet.addRow([
      item.room,
      new Date(item.timestamp.getFullYear(), item.timestamp.getMonth(), item.timestamp.getDate()),
      item.timestamp.toLocaleTimeString('nl-NL', { hour: '2-digit', minute: '2-digit', second: '2-digit' }),
      item.value,
      item.statusText,
    ]);
    row.height = 20;

    const bgArgb = index % 2 === 1 ? 'FFF8FAFC' : 'FFFFFFFF';
    row.eachCell((cell, colNumber) => {
      cell.font = { name: 'Calibri', size: 10.5, color: { argb: 'FF1E293B' } };
      cell.fill = { type: 'pattern', pattern: 'solid', fgColor: { argb: bgArgb } };
      cell.border = {
        bottom: { style: 'thin', color: { argb: 'FFE2E8F0' } },
      };
      cell.alignment = { vertical: 'middle', horizontal: colNumber === 4 ? 'right' : 'left' };
    });

    const dateCell = row.getCell(2);
    dateCell.numFmt = 'dd-mm-yyyy';

    const valueCell = row.getCell(4);
    valueCell.numFmt = '0.0';

    const statusCell = row.getCell(5);
    if (item.status === 'te-hoog') {
      statusCell.fill = { type: 'pattern', pattern: 'solid', fgColor: { argb: 'FFFEF3C7' } };
      statusCell.font = { name: 'Calibri', size: 10.5, bold: true, color: { argb: 'FFB45309' } };
    } else if (item.status === 'te-laag') {
      statusCell.fill = { type: 'pattern', pattern: 'solid', fgColor: { argb: 'FFFEE2E2' } };
      statusCell.font = { name: 'Calibri', size: 10.5, bold: true, color: { argb: 'FFB91C1C' } };
    } else {
      statusCell.fill = { type: 'pattern', pattern: 'solid', fgColor: { argb: 'FFD1FAE5' } };
      statusCell.font = { name: 'Calibri', size: 10.5, bold: true, color: { argb: 'FF065F46' } };
    }
  });

  // Activeer Excel AutoFilter over koprij + alle datarows
  sheet.autoFilter = {
    from: 'A4',
    to: `E${4 + rows.length}`,
  };

  sheet.columns = [
    { width: 12 },
    { width: 14 },
    { width: 12 },
    { width: 20 },
    { width: 32 },
  ];

  const buffer = await workbook.xlsx.writeBuffer();
  const blob = new Blob([buffer], {
    type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
  });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  const safeRoom = room.replace(/\s+/g, '_');
  link.href = url;
  link.download = `sensordata_${safeRoom}_${sensorId}_${periodId}.xlsx`;
  document.body.appendChild(link);
  link.click();
  document.body.removeChild(link);
  URL.revokeObjectURL(url);
}

