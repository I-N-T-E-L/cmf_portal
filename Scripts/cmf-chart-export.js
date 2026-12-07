(function (root) {
    'use strict';

    var libraryReady;
    var nativeChartTypes = ['bar', 'horizontal-bar', 'line', 'area', 'stacked', 'stacked-percent', 'pie', 'donut', 'scatter', 'combo'];

    function supportsEditablePowerPoint(payload) {
        return !!payload && nativeChartTypes.indexOf(payload.ChartType) !== -1;
    }

    function loadLibrary() {
        if (typeof root.PptxGenJS === 'function') return Promise.resolve();
        if (libraryReady) return libraryReady;
        libraryReady = new Promise(function (resolve, reject) {
            var frame = document.createElement('iframe');
            frame.hidden = true;
            frame.title = 'PowerPoint export';
            var timer = root.setTimeout(function () { fail(); }, 15000);
            function fail() {
                root.clearTimeout(timer);
                frame.remove();
                libraryReady = null;
                reject(new Error('The PowerPoint export library could not be loaded.'));
            }
            frame.onload = function () {
                var script = frame.contentDocument.createElement('script');
                script.src = new URL('Scripts/pptxgenjs-4.0.1.bundle.js', document.baseURI).href;
                script.onerror = fail;
                script.onload = function () {
                    if (typeof frame.contentWindow.PptxGenJS !== 'function') { fail(); return; }
                    root.clearTimeout(timer);
                    root.PptxGenJS = frame.contentWindow.PptxGenJS;
                    resolve();
                };
                frame.contentDocument.head.appendChild(script);
            };
            document.body.appendChild(frame);
        });
        return libraryReady;
    }

    function chartData(payload, labels) {
        return payload.Series.map(function (row) {
            return { name: row.Name, labels: labels.slice(),
                values: (Array.isArray(row.NumericData) ? row.NumericData : row.Data).slice() };
        });
    }

    function createDeck(payload, chart) {
        if (!supportsEditablePowerPoint(payload))
            throw new Error('This chart type is not supported as a native PowerPoint chart.');
        if (!root.isCmfPulseChartPayloadValid(payload) || !chart || typeof root.PptxGenJS !== 'function')
            throw new Error('Editable chart export is unavailable.');
        var deck = new root.PptxGenJS();
        deck.defineLayout({ name: 'CMF_CHART', width: 13.333333, height: 7.5 });
        deck.layout = 'CMF_CHART';
        deck.author = 'CMF Portal';
        deck.subject = 'Editable CMF chart snapshot';
        deck.title = payload.Title || 'CMF graph';
        deck.lang = 'en-US';
        var slide = deck.addSlide();
        slide.background = { color: 'FFFFFF' };
        slide.addNotes('Source chart snapshot (blank measurements remain unavailable):\n' + JSON.stringify(payload));
        var rendered = chart.getOption(), title = (rendered.title || [])[0] || {};
        if (title.show !== false && title.text) slide.addText(String(title.text), {
            x: 0.45, y: 0.25, w: 12.4, h: 0.45, fontFace: 'Intel Clear', fontSize: 18,
            bold: true, color: '24354E', margin: 0 });
        if (title.show !== false && title.subtext) slide.addText(String(title.subtext), {
            x: 0.45, y: 0.75, w: 12.4, h: 0.4, fontFace: 'Intel Clear', fontSize: 11, color: '526980', margin: 0 });
        var colors = root.getCmfPulseChartColors().map(function (color) { return color.replace('#', ''); });
        var categoryAxis = (rendered.xAxis || []).concat(rendered.yAxis || []).filter(function (axis) { return axis.type === 'category'; })[0];
        var labelFormatter = categoryAxis ? categoryAxis.axisLabel.formatter : (rendered.legend || [])[0] && rendered.legend[0].formatter;
        var labels = payload.Categories.map(function (name, index) {
            if (payload.ChartType === 'scatter' && typeof rendered.series[0].label.formatter === 'function')
                return rendered.series[0].label.formatter({ name: name, dataIndex: index });
            return typeof labelFormatter === 'function' ? labelFormatter(name, index) : name;
        });
        var data = chartData(payload, labels);
        var valueUnit = payload.Series.every(function (row) { return /%|\bpercent(?:age)?\b/i.test(row.Name); }) ? '"%"'
            : payload.Series.every(function (row) { return /\(days?\)/i.test(row.Name); }) ? '" days"' : '';
        var valueFormat = payload.Series.some(function (row) { return Array.isArray(row.NumericData); }) ? 'General' : '0';
        var options = { x: 0.45, y: 1.25, w: 12.4, h: 5.8,
            showTitle: false, showLegend: data.length > 1, legendPos: 'b', legendFontFace: 'Intel Clear', legendFontSize: 10,
            chartColors: colors, chartArea: { fill: { color: 'FFFFFF', transparency: payload.ShowBackground === false ? 100 : 0 } },
            catAxisLabelFontFace: 'Intel Clear', catAxisLabelFontSize: 10, catAxisLabelColor: '24354E',
            catAxisLabelFrequency: 1, catAxisLabelRotate: payload.Categories.length > 6 ? 45 : 0,
            valAxisLabelFontFace: 'Intel Clear', valAxisLabelFontSize: 10, valAxisLabelColor: '526980',
            valAxisMinVal: 0, valAxisLabelFormatCode: valueFormat,
            valGridLine: { color: 'E6EDF3', size: 0.5 }, showValue: true,
            displayBlanksAs: 'gap', lineSmooth: false, lineSize: 2, lineDataSymbol: 'circle', lineDataSymbolSize: 4,
            showCatName: false, showPercent: false, showLabel: true,
            dataLabelColor: '24354E', dataLabelFontFace: 'Intel Clear', dataLabelFontSize: 10,
            dataLabelFormatCode: valueFormat + valueUnit };
        var type = payload.ChartType;
        if (type === 'scatter') {
            data = [{ name: payload.Series[0].Name, values: payload.Series[0].Data.slice() },
                { name: payload.Series[1].Name, labels: labels.slice(), values: payload.Series[1].Data.slice() }];
            options.showLegend = false;
            options.showCatAxisTitle = true; options.catAxisTitle = payload.Series[0].Name;
            options.showValAxisTitle = true; options.valAxisTitle = payload.Series[1].Name;
            options.showLabel = true;
            options.dataLabelFormatScatter = 'customXY'; options.dataLabelFontSize = 10;
            options.lineSize = 0; options.lineDataSymbolSize = 8;
            slide.addChart(deck.ChartType.scatter, data, options);
        } else if (type === 'combo') {
            var groups = ['bar', 'line'].map(function (seriesType) {
                var indices = data.map(function (_, index) { return index; })
                    .filter(function (index) { return rendered.series[index].type === seriesType; });
                return { type: seriesType === 'line' ? deck.ChartType.line : deck.ChartType.bar,
                    data: indices.map(function (index) { return data[index]; }),
                    options: { chartColors: indices.map(function (index) { return colors[index % colors.length]; }),
                        secondaryValAxis: false, secondaryCatAxis: false } };
            }).filter(function (group) { return group.data.length > 0; });
            slide.addChart(groups, options);
        } else {
            var nativeType = type === 'pie' ? deck.ChartType.pie : type === 'donut' ? deck.ChartType.doughnut
                : type === 'line' ? deck.ChartType.line : type === 'area' ? deck.ChartType.area : deck.ChartType.bar;
            options.barDir = type === 'horizontal-bar' ? 'bar' : 'col';
            options.barGrouping = type === 'stacked-percent' ? 'percentStacked' : type === 'stacked' ? 'stacked' : 'clustered';
            if (type === 'horizontal-bar') { options.catAxisLabelRotate = 0; options.catAxisOrientation = 'maxMin'; }
            if (type === 'area') { options.catAxisLabelRotate = 0; options.barGrouping = 'stacked'; }
            if (type === 'stacked-percent') options.valAxisLabelFormatCode = '0%';
            if (type === 'pie' || type === 'donut') {
                options.showLegend = true; options.showLabel = false; options.showPercent = true;
                options.dataLabelPosition = 'bestFit'; options.dataLabelFontSize = 10; options.holeSize = 60;
            }
            slide.addChart(nativeType, data, options);
        }
        return deck;
    }

    async function download(domId) {
        var dom = document.getElementById(domId);
        var chart = dom && root.echarts.getInstanceByDom(dom);
        var payload = dom && dom._cmfPulseChartPayload;
        if (!supportsEditablePowerPoint(payload))
            throw new Error('This chart type is not supported as a native PowerPoint chart.');
        await loadLibrary();
        var deck = createDeck(payload, chart);
        var blob = await deck.write({ outputType: 'blob' });
        var url = root.URL.createObjectURL(blob);
        var link = document.createElement('a');
        link.href = url;
        link.download = 'CMF_Trend_Graph_Editable.pptx';
        document.body.appendChild(link);
        try { link.click(); }
        finally {
            link.remove();
            root.setTimeout(function () { root.URL.revokeObjectURL(url); }, 1000);
        }
    }

    root.CMFChartExport = { supportsEditablePowerPoint: supportsEditablePowerPoint, createDeck: createDeck, download: download };
})(window);