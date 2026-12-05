const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { test } = require('node:test');

const source = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx'), 'utf8');

test('General Query uses canonical portal evidence instead of legacy Pulse SQL', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const start = server.indexOf('public static CmfGlobalAssistantResponse AskGlobalPortalAssistant(');
    const end = server.indexOf('public static CmfGlobalAssistantResponse GeneratePulsePowerPoint(', start);
    assert.ok(start >= 0 && end > start);
    assert.match(server.slice(start, end), /CmfGeneralQueryService\.ProcessQuery\(/);
    assert.match(server.slice(start, end), /BuildGeneralQueryContext/);
});

test('General Query pending aging uses canonical pending membership, active statuses and date scope', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const start = server.indexOf('private void AddGeneralQueryPendingAging(');
    const method = server.slice(start, server.indexOf('private static void AddGeneralQueryTable(', start));
    assert.ok(start > 0);
    assert.match(method, /BuildPendingAskSourceSql\(connection, platform, "pending_age_src"\)/);
    assert.match(method, /GetDashboardDateFilter\(\)\.BuildPendingPredicate\("pending_age_src"\)/);
    assert.match(method, /CmfPlatformCatalog\.CreateReadCommand\(sql, connection\)/);
    assert.match(method, /NOT IN \('complete', 'rejected'\)/);
    assert.match(method, /DATEDIFF\(DAY, TRY_CAST\(pending_age_src\.date_cmf_ask AS DATE\), CAST\(GETDATE\(\) AS DATE\)\)/);
    assert.match(method, /reader\.IsDBNull\(0\) \? \(int\?\)null/);
    assert.match(method, /CmfGeneralQueryService\.AddPendingAgingEvidence\(context, label, ages, pendingTotal\)/);
});

test('General Query rich records retain canonical scope, actual owners and request dates', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const start = server.indexOf('private void AddGeneralQueryRecordEvidence(');
    const method = server.slice(start, server.indexOf('private void AddGeneralQueryPendingAging(', start));
    assert.ok(start > 0);
    assert.match(method, /BuildSummaryIssueComponentSourceSql\(platform, true, false, false, true\)/);
    assert.match(method, /BuildSummaryIssueComponentSourceSql\(platform, false, false, false, true\)/);
    assert.match(method, /BuildPendingAskSourceSql\(connection, platform, "general_pending_src"\)/);
    assert.match(method, /BuildPendingPredicate\("general_pending_src"\)/);
    assert.match(method, /general_pending_src\.source_platform = issue\.source_platform/);
    assert.match(method, /CmfPlatformCatalog\.CreateReadCommand/);
    assert.match(method, /AddRecordEvidence\(context, label, issues, pending, question, acceptedTotal, pendingTotal\)/);
    assert.match(server, /"priority", "regression", "ww_submitted"/);
    assert.doesNotMatch(source, /sendCmfPulseSuggestion\('Summarize current CMF disposition TPT, resolution TPT and active critical TPT/);
});

test('General Query takes the active dashboard scope without changing Trend or Issue List scope', () => {
    const send = source.slice(source.indexOf('        function sendCmfPulsePrompt('));
    const expression = send.match(/var currentPlatform = ([\s\S]*?);/)[1];
    const context = { feature: 'general', activeTab: 'Dashboard', window: { CMF_PORTAL: { currentDashboardPlatform: 'CMF_OVERALL_ALL_COMPONENTS_TABLE' } },
        getIssuePendingPlatformValue: () => 'CMF_NVL_H_ALL_COMPONENTS_TABLE' };
    assert.equal(vm.runInNewContext(expression, context), 'CMF_OVERALL_ALL_COMPONENTS_TABLE');
    context.window.CMF_PORTAL.currentDashboardPlatform = 'CMF_NVL_Hx_ALL_COMPONENTS_TABLE';
    assert.equal(vm.runInNewContext(expression, context), 'CMF_NVL_Hx_ALL_COMPONENTS_TABLE');
    context.feature = 'trend';
    assert.equal(vm.runInNewContext(expression, context), 'CMF_NVL_H_ALL_COMPONENTS_TABLE');
    context.feature = 'general';
    context.activeTab = 'Issue List';
    assert.equal(vm.runInNewContext(expression, context), 'CMF_NVL_H_ALL_COMPONENTS_TABLE');
});

function createPulseFeatures() {
    const elements = new Map();
    const platforms = [];
    const content = [...source.matchAll(/<input type="checkbox" name="cmfPulseContent" value="([^"]+)"([^>]*)\/>/g)].map(match => ({ value: match[1], checked: match[2].includes('checked=') }));
    function element(tag = 'div') {
        return { tagName: tag.toUpperCase(), value: '', hidden: false, attributes: {}, style: {}, children: [],
            querySelector(selector) { return this.children.find(child => (child.className || '').split(' ').includes(selector.slice(1))) || this.children.map(child => child.querySelector(selector)).find(Boolean) || null; },
            querySelectorAll() { return this.children.flatMap(child => [...(child.tagName === 'INPUT' ? [child] : []), ...child.querySelectorAll()]); },
            replaceChildren() { this.children.forEach(child => { delete child.parentNode; }); this.children = []; },
            get firstChild() { return this.children[0] || null; },
            appendChild(child) { if (child.parentNode) child.parentNode.removeChild(child); child.parentNode = this; this.children.push(child); return child; },
            insertBefore(child, reference) {
                if (child.parentNode) child.parentNode.removeChild(child);
                child.parentNode = this;
                const index = this.children.indexOf(reference);
                this.children.splice(index < 0 ? this.children.length : index, 0, child);
                return child;
            },
            removeChild(child) { this.children = this.children.filter(item => item !== child); delete child.parentNode; return child; },
            click() { if (!this.disabled) { this.checked = !this.checked; if (this.onchange) this.onchange(); } },
            setAttribute(name, value) { this.attributes[name] = value; }, focus() { this.focused = true; } };
    }
    const context = vm.createContext({ window: {}, document: { createElement: element, querySelectorAll: selector => selector.startsWith('.platform-chip') ? platforms : selector.includes(':checked') ? content.filter(checkbox => checkbox.checked) : content, getElementById(id) {
        if (!elements.has(id)) elements.set(id, element());
        return elements.get(id);
    } } });
    const start = source.indexOf("        window._cmfPulseFeature = 'general';");
    const end = source.indexOf('        function openCmfPulseDrawer(', start);
    assert.ok(start > 0 && end > start);
    vm.runInContext(source.slice(start, end), context);
    return { context, elements, content, platforms, element: id => context.document.getElementById(id) };
}

test('Pulse selected-platform exports validate exact table IDs without history fallback or a six-platform cap', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const service = fs.readFileSync(path.join(__dirname, '..', '..', 'App_Code', 'CmfGlobalAssistantService.cs'), 'utf8');
    assert.match(server, /GeneratePulsePowerPoint\(List<string> selectedPlatforms, List<string> contentSections\)/);
    assert.match(server, /contentSections, BuildPulsePortalTableSections, selectedPlatforms\)/);
    assert.match(service, /explicitTables\.Any\(table => !available\.ContainsKey\(table\)\)/);
    assert.match(service, /targetTables = explicitTables \?\? ResolveTargetPlatforms\(cleanPrompt, activePlatform, history\)/);
    assert.match(service, /explicitTables != null && platformMetrics.Count != explicitTables.Count/);
    assert.match(service, /reportTables = explicitTables \?\? platformMetrics/);
});

test('Pulse feature tabs isolate drafts, selection, and PPT controls without issuing requests', () => {
    const view = createPulseFeatures();
    view.element('cmfPulseInput').value = 'General draft';
    view.context.setCmfPulseFeature('ppt');
    assert.equal(view.element('cmfPulsePanel_general').hidden, true);
    assert.equal(view.element('cmfPulsePanel_ppt').hidden, false);
    assert.equal(view.element('cmfPulseTab_ppt').attributes['aria-selected'], 'true');
    assert.equal(view.element('cmfPulseSubmitBtn').textContent, 'Generate');
    assert.equal(view.element('cmfPulseSubmitBtn').hidden, false);
    assert.equal(view.element('cmfPulseSubmitBtn').disabled, true);
    assert.equal(view.element('cmfPulseInput').hidden, true);
    view.element('cmfPulseInput').value = 'PPT draft';
    view.context.setCmfPulseFeature('trend');
    assert.equal(view.element('cmfPulseSubmitBtn').textContent, 'Generate Graph');
    view.context.setCmfPulseFeature('general');
    assert.equal(view.element('cmfPulseInput').value, 'General draft');
    view.context.setCmfPulseFeature('ppt');
    assert.equal(view.element('cmfPulseInput').value, 'PPT draft');
    const pptStart = source.indexOf('<section id="cmfPulsePanel_ppt"');
    const trendStart = source.indexOf('<section id="cmfPulsePanel_trend"');
    const content = source.indexOf('id="cmfPulseContentOptions"', pptStart);
    assert.ok(pptStart < content && content < trendStart);
    assert.doesNotMatch(source, /cmfPulseTemplateSelect|PPT Report Template:/);
    assert.deepEqual(view.content.map(checkbox => checkbox.value), ['component_summary', 'design_summary', 'open_cmf_issues', 'pending_cmf_review']);
    assert.ok(view.content.every(checkbox => checkbox.checked));
    assert.match(source, /\.cmf-pulse-feature-panel \.cmf-pulse-template-bar\s*\{[^}]*flex:\s*0 0 auto;[^}]*max-height:\s*65%/);
    assert.match(source, /\.cmf-pulse-pptx-card\s*\{[^}]*flex-wrap:\s*wrap/);
    assert.match(source, /\.cmf-pulse-msg\.is-pptx\s*\{[^}]*align-self:\s*center;[^}]*width:\s*92%/);
    assert.match(source, /\.cmf-pulse-pptx-card\s*\{[^}]*margin:\s*0 auto;[^}]*flex-direction:\s*column;[^}]*justify-content:\s*center/);
    assert.match(source, /\.cmf-pulse-pptx-meta\s*\{[^}]*min-width:\s*0;[^}]*overflow-wrap:\s*anywhere/);
    assert.match(source, /\.cmf-pulse-pptx-meta\s*\{[^}]*text-align:\s*center/);
    assert.match(source, /class="cmf-insights cmf-pulse-feature-navigation"/);
    assert.match(source, /\.cmf-pulse-drawer \.cmf-pulse-feature-navigation\s*\{[^}]*flex:\s*0 0 auto;[^}]*min-height:\s*52px;[^}]*overflow:\s*visible/);
});

test('Pulse feature tabs support arrow keys, Home and End with roving keyboard focus', () => {
    const view = createPulseFeatures();
    let prevented = 0;
    for (const [key, feature] of [['ArrowLeft', 'trend'], ['Home', 'general'], ['ArrowRight', 'ppt'], ['End', 'trend']]) {
        view.context.handleCmfPulseFeatureKeydown({ key, preventDefault() { prevented++; } });
        assert.equal(view.context.window._cmfPulseFeature, feature);
        assert.equal(view.element('cmfPulseTab_' + feature).attributes.tabindex, '0');
        assert.equal(view.element('cmfPulseTab_' + feature).focused, true);
    }
    view.context.handleCmfPulseFeatureKeydown({ key: 'Tab' });
    assert.equal(prevented, 4);
    view.context.setCmfPulseFeature('invalid');
    assert.equal(view.context.window._cmfPulseFeature, 'trend');
});

test('Pulse header uses flush Windows-style caption controls with synchronized expand and restore icons', () => {
    const view = createPulseFeatures();
    const definition = source.match(/        function toggleCmfPulseWideMode\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    let wide = false;
    view.element('cmfPulseDrawer').classList = { toggle(name) {
        assert.equal(name, 'is-wide');
        wide = !wide;
        return wide;
    } };
    const button = view.element('cmfPulseWideBtn');
    const icon = { className: 'fas fa-arrows-alt-h cmf-pulse-diagonal-arrow' };
    button.querySelector = selector => { assert.equal(selector, 'i'); return icon; };
    vm.runInContext(definition[0], view.context);
    for (const isWide of [true, false]) {
        view.context.toggleCmfPulseWideMode();
        assert.equal(wide, isWide);
        assert.equal(icon.className, isWide ? 'far fa-clone' : 'fas fa-arrows-alt-h cmf-pulse-diagonal-arrow');
        assert.equal(button.title, isWide ? 'Restore compact view' : 'Maximize to wide view');
        assert.equal(button.attributes['aria-label'], button.title);
        assert.equal(button.attributes['aria-pressed'], String(isWide));
        assert.equal(button.textContent, undefined);
    }
    assert.match(source, /\.cmf-pulse-head-actions\s*\{[^}]*position:\s*absolute;[^}]*top:\s*0;[^}]*right:\s*0;[^}]*gap:\s*0;/);
    assert.match(source, /\.cmf-pulse-head-actions \.cmf-pulse-icon-btn\s*\{[^}]*flex:\s*0 0 46px;[^}]*width:\s*46px;[^}]*height:\s*32px;[^}]*border:\s*0;[^}]*border-radius:\s*0;[^}]*background:\s*rgba\(255, 255, 255, 0\.10\);/);
    assert.match(source, /\.cmf-pulse-head-actions \.cmf-pulse-close-btn:hover\s*\{[^}]*background:\s*#c42b1c;/);
    assert.match(source, /\.cmf-pulse-head-actions \.cmf-pulse-close-btn:active\s*\{[^}]*background:\s*#a92316;/);
    assert.match(source, /\.cmf-pulse-head-actions \.cmf-pulse-icon-btn:focus-visible\s*\{[^}]*outline:\s*2px solid #fff;[^}]*outline-offset:\s*-3px;/);
    assert.match(source, /\.cmf-pulse-drawer-head\s*\{[^}]*padding:\s*12px 108px 12px 16px;/);
    assert.match(source, /id="cmfPulseWideBtn"[^>]*aria-pressed="false"><i class="fas fa-arrows-alt-h cmf-pulse-diagonal-arrow" aria-hidden="true"><\/i><\/button>/);
    assert.match(source, /\.cmf-pulse-head-actions \.cmf-pulse-icon-btn > i\s*\{[^}]*display:\s*inline-flex;[^}]*align-items:\s*center;[^}]*justify-content:\s*center;[^}]*width:\s*16px;[^}]*height:\s*16px;[^}]*line-height:\s*1;[^}]*transform-origin:\s*center;/);
    assert.match(source, /\.cmf-pulse-head-actions \.cmf-pulse-diagonal-arrow\s*\{[^}]*transform:\s*rotate\(-45deg\) scaleY\(0\.65\);/);
    assert.match(source, /class="cmf-pulse-icon-btn cmf-pulse-close-btn"[^>]*aria-label="Close Ask CMF Pulse"><i class="fas fa-times" aria-hidden="true"><\/i><\/button>/);
});

test('Pulse header uses a four-second white trace while the launcher retains its RGB heartbeat and reduced motion', () => {
    const header = source.slice(source.indexOf('<h2 class="cmf-pulse-drawer-title">'), source.indexOf('</h2>', source.indexOf('<h2 class="cmf-pulse-drawer-title">')));
    const launcher = source.slice(source.indexOf('<button type="button" id="cmfPulseFloatingLauncher"'), source.indexOf('</button>', source.indexOf('<button type="button" id="cmfPulseFloatingLauncher"')));
    assert.match(header, /<span class="cmf-pulse-icon-option cmf-pulse-heartbeat" aria-hidden="true"><svg[^>]*aria-hidden="true" focusable="false">/);
    const headerPaths = [...header.matchAll(/<path class="([^"]+)"(?: pathLength="([^"]+)")? d="([^"]+)"/g)];
    assert.deepEqual(headerPaths.map(match => match[1]), ['cmf-pulse-icon-track', 'cmf-pulse-icon-trace']);
    assert.equal(headerPaths[1][2], '100');
    assert.equal(headerPaths[0][3], headerPaths[1][3]);
    assert.doesNotMatch(header, /linearGradient|pattern|cmf-pulse-gradient-band|cmfPulseHeaderRgb/);
    for (const [markup, prefix] of [[launcher, 'cmfPulseLauncherRgb']]) {
        assert.equal((markup.match(/class="cmf-pulse-icon-option cmf-pulse-heartbeat"/g) || []).length, 1);
        assert.match(markup, /<span class="cmf-pulse-icon-option cmf-pulse-heartbeat" aria-hidden="true"><svg[^>]*aria-hidden="true" focusable="false">[\s\S]*?<\/svg><\/span>\s*<span>Ask CMF Pulse<\/span>/);
        assert.ok(markup.includes('<path class="cmf-pulse-icon-trace" stroke="url(#' + prefix + 'Track)"'));
        assert.ok(markup.includes('<linearGradient id="' + prefix + '" gradientUnits="userSpaceOnUse" x1="0" y1="0" x2="20" y2="0" spreadMethod="repeat">'));
        assert.ok(markup.includes('<pattern id="' + prefix + 'Track" patternUnits="userSpaceOnUse" width="20" height="20">'));
        assert.match(markup, /<rect class="cmf-pulse-gradient-band" x="-20" y="0" width="40" height="20"/);
        assert.ok(markup.includes('fill="url(#' + prefix + ')"'));
        assert.equal((markup.match(/<path /g) || []).length, 1);
        const colors = [...markup.matchAll(/<stop offset="([^"]+)" stop-color="([^"]+)"/g)];
        assert.deepEqual(colors.map(stop => stop[2]), ['#ff5b73', '#45f0a3', '#5a9dff', '#ff5b73']);
        assert.equal(colors[0][1], '0');
        assert.equal(colors.at(-1)[1], '100%');
    }
    assert.doesNotMatch(source, /cmf-pulse-orb|cmfPulseOrbRing|cmf-pulse-icon-options|cmf-pulse-waveform|cmf-pulse-sparkles|cmf-pulse-ai-chip|cmf-pulse-nodes|cmf-pulse-radar|cmf-pulse-infinity|cmf-pulse-processing-grid/);
    assert.match(source, /\.cmf-pulse-icon-option\s*\{[^}]*width:\s*20px;[^}]*height:\s*20px;[^}]*flex:\s*0 0 20px;/);
    assert.match(source, /\.cmf-pulse-drawer-title\s*\{[^}]*flex-wrap:\s*wrap;/);
    const duration = Number(source.match(/animation: cmfPulseHeartbeatRgb ([\d.]+)s infinite linear/)[1]);
    assert.equal(duration, 4);
    assert.match(source, /@keyframes cmfPulseHeartbeatRgb\s*\{\s*from \{ transform: translateX\(0\); \}\s*to \{ transform: translateX\(20px\); \}/);
    const iconCss = source.slice(source.indexOf('    .cmf-pulse-icon-option {'), source.indexOf('    .cmf-pulse-header-btn {'));
    assert.match(iconCss, /\.cmf-pulse-drawer-title \.cmf-pulse-icon-track\s*\{\s*stroke:\s*rgba\(255, 255, 255, 0\.25\);/);
    assert.match(iconCss, /\.cmf-pulse-drawer-title \.cmf-pulse-icon-trace\s*\{\s*stroke:\s*#fff;[^}]*stroke-dasharray:\s*25 100;[^}]*stroke-dashoffset:\s*125;[^}]*animation:\s*cmfPulseHeaderTrace 4s infinite linear;/);
    assert.match(iconCss, /@keyframes cmfPulseHeaderTrace\s*\{\s*from \{ stroke-dashoffset: 125; \}\s*to \{ stroke-dashoffset: 0; \}/);
    assert.match(source, /@media \(prefers-reduced-motion:\s*reduce\)\s*\{\s*\.cmf-pulse-icon-option,\s*\.cmf-pulse-icon-option \*,\s*\.cmf-pulse-fab\s*\{\s*animation:\s*none !important;/);
    assert.match(iconCss, /@media \(prefers-reduced-motion:\s*reduce\)[\s\S]*\.cmf-pulse-drawer-title \.cmf-pulse-icon-trace\s*\{\s*stroke-dasharray:\s*none;/);
});

test('Pulse feature tabs keep busy state local to the submitting feature', () => {
    const view = createPulseFeatures();
    view.context.getCmfPulseFeatureState('ppt').busy = true;
    view.context.setCmfPulseFeature('ppt');
    assert.equal(view.element('cmfPulseSubmitBtn').disabled, true);
    view.context.setCmfPulseFeature('general');
    assert.equal(view.element('cmfPulseSubmitBtn').disabled, false);
    assert.equal(view.element('cmfPulseSubmitBtn').textContent, 'Send');
});

test('Pulse dashboard tooltips stay hidden while the drawer is open without hiding drawer chart tooltips', () => {
    assert.match(source, /body:has\(#cmfPulseDrawer\.show\) \.cmf-dashboard-chart-tooltip\s*\{\s*display:\s*none !important;\s*pointer-events:\s*none !important;/);
    assert.equal([...source.matchAll(/className: 'cmf-dashboard-chart-tooltip'/g)].length, 3);
    assert.match(source, /tooltip: \{ className: 'cmf-dashboard-chart-tooltip', trigger: 'axis'/);
    for (const chart of ['homeOverallPendingPieChart', 'homeMilestoneSummaryPieChart']) {
        const start = source.indexOf('window.CMF_PORTAL.' + chart + '.setOption({');
        assert.ok(start > 0);
        assert.match(source.slice(start, start + 300), /tooltip:\s*\{\s*className: 'cmf-dashboard-chart-tooltip'/);
    }
    const start = source.indexOf('        function renderCmfPulseInlineChart(');
    assert.ok(start > 0);
    const inlineChart = source.slice(start, source.indexOf('\n        function ', start + 20));
    assert.doesNotMatch(inlineChart, /cmf-dashboard-chart-tooltip/);
});

function createPulseConversation() {
    const view = createPulseFeatures();
    view.platforms.push(...['NVL-H', 'NVL-Hx', 'PTL'].map(name => ({ getAttribute: () => name, querySelector: () => ({ textContent: name }) })));
    view.context.getCmfPulseFeatureState('ppt').selectedPlatforms = ['NVL-H'];
    const requests = [];
    const pending = [];
    const messages = [];
    view.context.collectLiveDashboardContext = () => 'Dashboard context';
    view.context.getIssuePendingPlatformValue = () => 'NVL';
    view.context.appendCmfPulseMessage = (...args) => {
        const message = { role: args[0], text: args[1], chart: args[2], pptxUrl: args[3], feedbackPrompt: args[5], feedbackScope: args[6], feature: args[7], slideCount: args[8], isWarning: args[9] };
        messages.push(message);
        message.node = view.context.document.createElement('div');
        message.node.className = 'cmf-pulse-msg';
        message.node.parentNode = { removeChild() { message.removed = true; } };
        return message.node;
    };
    view.context.fetch = (url, options) => {
        requests.push({ url, payload: JSON.parse(options.body) });
        return new Promise((resolve, reject) => pending.push({ resolve, reject }));
    };
    const definition = source.match(/        function sendCmfPulsePrompt\(promptOverride\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    vm.runInContext(definition[0], view.context);
    return { ...view, requests, messages, pending, complete(index, result) {
        pending[index].resolve({ ok: true, json: async () => ({ d: result }) });
    } };
}

test('General Query sends its complete history without imposing the Trend history window', async () => {
    for (const feature of ['general', 'trend']) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature(feature);
        const state = view.context.getCmfPulseFeatureState(feature);
        for (let index = 0; index < 20; index++) state.history.push({ Role: 'user', Text: 'Turn ' + index });
        const reply = view.context.sendCmfPulsePrompt('Continue the conversation');
        assert.equal(view.requests[0].payload.history.length, feature === 'general' ? 20 : 6);
        assert.equal(view.requests[0].payload.history[0].Text, feature === 'general' ? 'Turn 0' : 'Turn 14');
        view.complete(0, { Success: true, Answer: 'Reviewed answer' });
        await reply;
    }
});

test('Pulse General and Trend loading bubbles place animated chat icons after the text only while pending and leave PPT unchanged', async () => {
    for (const feature of ['general', 'trend', 'ppt']) {
        const view = createPulseConversation();
        const appendMessage = view.context.appendCmfPulseMessage;
        view.context.appendCmfPulseMessage = (...args) => {
            const node = appendMessage(...args);
            const text = view.context.document.createElement('span');
            text.textContent = args[1];
            node.appendChild(text);
            return node;
        };
        view.context.setCmfPulseFeature(feature);
        const reply = view.context.sendCmfPulsePrompt('Compare current platform metrics');
        const loading = view.messages[1];
        assert.equal(loading.feature, feature);
        assert.equal(loading.node.firstChild.textContent, loading.text);
        if (feature === 'ppt') {
            assert.equal(loading.node.children.length, 1);
            assert.doesNotMatch(loading.node.className, /cmf-pulse-loading/);
        } else {
            assert.match(loading.node.className, /cmf-pulse-loading/);
            assert.equal(loading.node.attributes.role, 'status');
            assert.equal(loading.node.children.length, 2);
            const icon = loading.node.children[1];
            assert.equal(icon.className, 'cmf-pulse-icon-option cmf-pulse-chat-icon');
            assert.equal(icon.attributes['aria-hidden'], 'true');
            assert.match(icon.innerHTML, /<i class="far fa-comment" aria-hidden="true"><\/i>/);
            assert.match(icon.innerHTML, /cmf-pulse-chat-dots/);
        }
        view.complete(0, { Success: true, Answer: 'Current metrics' });
        await reply;
        assert.equal(loading.removed, true);
        assert.ok(view.messages.filter(message => !message.removed).every(message => message.node.children.length === 1));
    }
    assert.match(source, /animation: cmfPulseIconDot [^;]*infinite/);
    assert.match(source, /\.cmf-pulse-msg\.cmf-pulse-loading\s*\{[^}]*display:\s*flex;[^}]*width:\s*fit-content;[^}]*align-items:\s*center;[^}]*gap:\s*4px;/);
    assert.match(source, /\.cmf-pulse-loading > :first-child\s*\{\s*min-width:\s*0;/);
});

test('Pulse loading chat icons are removed on General and Trend request errors', async () => {
    for (const feature of ['general', 'trend']) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature(feature);
        const reply = view.context.sendCmfPulsePrompt('Compare current platform metrics');
        const loading = view.messages[1];
        assert.equal(loading.node.children.length, 1);
        view.pending[0].reject(new Error('Unavailable'));
        await reply;
        assert.equal(loading.removed, true);
        assert.equal(view.context.getCmfPulseFeatureState(feature).busy, false);
        assert.match(view.messages.at(-1).text, /Error communicating/);
    }
});

test('Pulse clear history is isolated to the active chat and disposes its resources without changing drafts or PPT selections', () => {
    for (const feature of ['general', 'trend']) {
        const view = createPulseFeatures();
        view.context.setCmfPulseFeature(feature);
        const other = feature === 'general' ? 'trend' : 'general';
        const state = view.context.getCmfPulseFeatureState(feature);
        const otherState = view.context.getCmfPulseFeatureState(other);
        state.history.push({ Role: 'user', Text: 'Previous question' });
        state.draft = 'Keep draft';
        otherState.history.push({ Role: 'assistant', Text: 'Keep other chat' });
        const otherHistory = otherState.history;
        const pptState = view.context.getCmfPulseFeatureState('ppt');
        pptState.selectedPlatforms = ['NVL-H'];
        const selections = JSON.stringify(view.content);
        view.element('cmfPulseInput').value = 'Keep draft';
        const container = view.element('cmfPulseMessages' + (feature === 'general' ? '' : '_trend'));
        const otherContainer = view.element('cmfPulseMessages' + (other === 'general' ? '' : '_trend'));
        container.appendChild(view.context.document.createElement('div'));
        const otherMessage = otherContainer.appendChild(view.context.document.createElement('div'));
        let chartsDisposed = 0;
        let downloadsDisposed = 0;
        const canvas = {};
        const card = { _cmfPulseDisposeDownload() { downloadsDisposed++; } };
        view.context.echarts = { getInstanceByDom(node) {
            assert.equal(node, canvas);
            return { dispose() { chartsDisposed++; } };
        } };
        container.querySelectorAll = selector => ({
            '.cmf-pulse-chart-canvas': [canvas],
            '.cmf-pulse-pptx-card': [card],
            '[id^="cmfPulseFbStatus_"]': [{ id: 'cmfPulseFbStatus_1' }]
        }[selector] || []);
        view.context.window._cmfPulseFeedbackPrompts = { 1: { prompt: 'Clear this' }, 2: { prompt: 'Keep other feedback' } };
        view.context.clearCmfPulseHistory();
        assert.equal(state.history.length, 0);
        assert.deepEqual(container.children, [view.element('cmfPulseMessageActions')]);
        assert.equal(container.scrollTop, 0);
        assert.equal(chartsDisposed, 1);
        assert.equal(downloadsDisposed, 1);
        assert.equal(view.context.window._cmfPulseFeedbackPrompts[1], undefined);
        assert.equal(view.context.window._cmfPulseFeedbackPrompts[2].prompt, 'Keep other feedback');
        assert.equal(otherState.history, otherHistory);
        assert.equal(otherContainer.children[0], otherMessage);
        assert.equal(view.element('cmfPulseInput').value, 'Keep draft');
        assert.equal(state.draft, 'Keep draft');
        assert.equal(view.element('cmfPulseInput').focused, true);
        assert.deepEqual(pptState.selectedPlatforms, ['NVL-H']);
        assert.equal(JSON.stringify(view.content), selections);
    }
});

test('Pulse clear history button hides for empty chats, is chat-only, accessible and disabled while its active request is busy', () => {
    const view = createPulseFeatures();
    for (const feature of ['general', 'trend', 'ppt']) {
        view.context.setCmfPulseFeature(feature);
        const state = view.context.getCmfPulseFeatureState(feature);
        const button = view.element('cmfPulseClearBtn');
        assert.equal(button.hidden, feature === 'ppt');
        assert.equal(button.disabled, false);
        assert.equal(button.attributes['aria-label'], feature === 'trend' ? 'Clear Trend Graph history' : 'Clear General Query history');
        state.busy = true;
        view.context.syncCmfPulseSubmitButton();
        assert.equal(button.disabled, true);
        const history = state.history;
        view.context.clearCmfPulseHistory();
        assert.equal(state.history, history);
        state.busy = false;
    }
    view.context.getCmfPulseFeatureState('ppt').history.push({ Role: 'user', Text: 'Do not clear PPT' });
    view.context.clearCmfPulseHistory();
    assert.equal(view.context.getCmfPulseFeatureState('ppt').history.length, 1);
    assert.match(source, /id="cmfPulseClearBtn"[^>]*type=|type="button"[^>]*id="cmfPulseClearBtn"/);
    assert.match(source, /id="cmfPulseClearBtn"[^>]*onclick="clearCmfPulseHistory\(\)"[^>]*aria-label="Clear General Query history"><i class="fas fa-trash" aria-hidden="true">/);
    assert.match(source, /\.cmf-pulse-clear-btn\[hidden\]\s*\{\s*display:\s*none;/);
    assert.match(source, /\.cmf-pulse-messages:not\(:has\(> \.cmf-pulse-msg\)\) \.cmf-pulse-message-actions\s*\{\s*display:\s*none;/);
});

test('Pulse clear control stays inside the active message area across tab switches and repeated clears', () => {
    const view = createPulseFeatures();
    const actions = view.element('cmfPulseMessageActions');
    const button = actions.appendChild(view.element('cmfPulseClearBtn'));
    for (const feature of ['general', 'trend', 'general', 'trend']) {
        view.context.setCmfPulseFeature(feature);
        const container = view.element('cmfPulseMessages' + (feature === 'general' ? '' : '_trend'));
        assert.equal(container.firstChild, actions);
        assert.equal(button.parentNode, actions);
        container.appendChild(view.context.document.createElement('div'));
        view.context.clearCmfPulseHistory();
        view.context.clearCmfPulseHistory();
        assert.deepEqual(container.children, [actions]);
        assert.equal(button.parentNode, actions);
    }
    const general = source.slice(source.indexOf('<section id="cmfPulsePanel_general"'), source.indexOf('<section id="cmfPulsePanel_ppt"'));
    assert.match(general, /id="cmfPulseMessages"[^>]*>\s*<div id="cmfPulseMessageActions"[^>]*>\s*<button[^>]*id="cmfPulseClearBtn"/);
    const composer = source.slice(source.indexOf('<div class="cmf-pulse-input-bar">'), source.indexOf('</aside>', source.indexOf('<div class="cmf-pulse-input-bar">')));
    assert.doesNotMatch(composer, /cmfPulseClearBtn|cmfPulseMessageActions/);
    assert.match(source, /\.cmf-pulse-message-actions\s*\{[^}]*position:\s*sticky;[^}]*justify-content:\s*flex-end;/);
    const overlay = source.match(/^    \.cmf-pulse-message-actions\s*\{([^}]*)\}/m)[1];
    assert.match(overlay, /height:\s*0;/);
    assert.match(overlay, /margin:\s*0 0 -12px;/);
    assert.match(overlay, /padding:\s*0;/);
    assert.match(overlay, /background:\s*transparent;/);
    assert.match(overlay, /pointer-events:\s*none;/);
    assert.match(source, /\.cmf-pulse-clear-btn\s*\{[^}]*border:\s*1px solid #b8c8d8;[^}]*background:\s*transparent;[^}]*pointer-events:\s*auto;/);
    assert.match(source, /\.cmf-pulse-clear-btn:hover:not\(:disabled\)\s*\{[^}]*background:\s*#fff1f0;[^}]*border-color:\s*#f0b4ae;/);
});

test('Pulse clear history resets follow-up context for the next request and cannot clear an in-flight reply', async () => {
    for (const feature of ['general', 'trend']) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature(feature);
        const state = view.context.getCmfPulseFeatureState(feature);
        state.history.push({ Role: 'user', Text: 'Old HSD context' });
        view.context.clearCmfPulseHistory();
        const reply = view.context.sendCmfPulsePrompt('Start a fresh conversation');
        assert.deepEqual(view.requests[0].payload.history, []);
        assert.equal(view.element('cmfPulseClearBtn').disabled, true);
        const history = state.history;
        view.context.clearCmfPulseHistory();
        assert.equal(state.history, history);
        view.complete(0, { Success: true, Answer: 'Fresh answer' });
        await reply;
        assert.equal(state.history.length, 2);
        assert.equal(view.element('cmfPulseClearBtn').disabled, false);
        view.context.clearCmfPulseHistory();
        assert.equal(state.history.length, 0);
        view.context.clearCmfPulseHistory();
        assert.equal(state.history.length, 0);
        assert.equal(view.requests.length, 1);
    }
});

test('Pulse General Query removes hardcoded suggestions and keeps its conversation', () => {
    const start = source.indexOf('<section id="cmfPulsePanel_general"');
    const panel = source.slice(start, source.indexOf('</section>', start));
    assert.ok(start > 0);
    assert.doesNotMatch(panel, /cmf-pulse-chips|cmf-pulse-suggestion-menu|sendCmfPulseSuggestion/);
    assert.match(panel, /id="cmfPulseMessages"[^>]*aria-live="polite"/);
});

test('Pulse Trend suggestions retain supported comparisons in a bounded catalog', () => {
    for (const [feature, minimum] of [['trend', 6]]) {
        const start = source.indexOf('<section id="cmfPulsePanel_' + feature + '"');
        const end = source.indexOf('<div id="cmfPulseMessages', start);
        const panel = source.slice(start, end);
        const suggestions = [...panel.matchAll(/onclick="(sendCmfPulseSuggestion\([^"]+\))"/g)];
        assert.ok(suggestions.length >= minimum, feature + ' does not cover its supported suggestion categories');
        assert.match(panel, /<details class="cmf-pulse-suggestion-menu">/);
        const labels = new Set();
        for (const match of suggestions) {
            let captured;
            vm.runInNewContext(match[1], { sendCmfPulseSuggestion(prompt, sections) { captured = { prompt, sections }; } });
            assert.ok(captured.prompt.length > 10);
            assert.ok(!labels.has(captured.prompt), 'Duplicate prompt in ' + feature);
            labels.add(captured.prompt);
            if (captured.sections) {
                assert.equal(feature, 'ppt');
                assert.ok(captured.sections.length > 0);
                assert.ok(captured.sections.every(key => ['component_summary', 'design_summary', 'open_cmf_issues', 'pending_cmf_review'].includes(key)));
            }
        }
    }
    assert.match(source, /\.cmf-pulse-feature-panel \.cmf-pulse-chips\s*\{[^}]*max-height:\s*32%;[^}]*overflow-y:\s*auto/);
    assert.match(source, /\.cmf-pulse-suggestion-list\s*\{[^}]*minmax\(0, 1fr\)/);
});

test('Pulse PPT picker groups and deduplicates all available platforms even when navigation is collapsed', () => {
    const view = createPulseFeatures();
    for (const [table, label] of [['CMF_OVERALL_ALL_COMPONENTS_TABLE', 'Overall'], ['first', 'NVL-H'], ['second', 'NVL-Hx'], ['third', 'PTL'], ['first', 'NVL-H']]) {
        view.platforms.push({ getAttribute: () => table, querySelector: () => ({ textContent: label }), getClientRects: () => [] });
    }
    view.context.setCmfPulseFeature('ppt');
    const picker = view.element('cmfPulsePlatformSelector');
    const checks = picker.querySelectorAll();
    assert.deepEqual(Array.from(view.context.getCmfPulsePptPlatforms(), item => item.label), ['NVL-H', 'NVL-Hx', 'PTL']);
    assert.equal(checks.length, 5);
    assert.equal(picker.children[2].children.length, 1);
    assert.ok(checks.every(check => !check.checked && !check.indeterminate));
    const family = picker.children[1];
    assert.equal(family.attributes['aria-label'], 'NVL platforms');
    family.children[0].children[0].click();
    assert.deepEqual(Array.from(view.context.getCmfPulseSelectedPlatforms(), item => item.label), ['NVL-H', 'NVL-Hx']);
    assert.equal(checks[0].indeterminate, true);
    assert.equal(checks[0].disabled, false);
    checks[2].click();
    assert.equal(checks[1].indeterminate, true);
    assert.equal(checks[1].checked, false);
    assert.equal(checks[1].disabled, false);
    checks[1].click();
    assert.deepEqual(Array.from(view.context.getCmfPulseSelectedPlatforms(), item => item.label), ['NVL-H', 'NVL-Hx']);
    assert.equal(checks[1].checked, true);
    checks[2].click();
    family.onclick({ target: family });
    assert.deepEqual(Array.from(view.context.getCmfPulseSelectedPlatforms(), item => item.label), ['NVL-H', 'NVL-Hx']);
    checks[2].click();
    family.onclick({ target: family.children[1] });
    assert.deepEqual(Array.from(view.context.getCmfPulseSelectedPlatforms(), item => item.label), ['NVL-H', 'NVL-Hx']);
    checks[2].click();
    picker.onclick({ target: picker });
    assert.equal(view.context.getCmfPulseSelectedPlatforms().length, 3);
    assert.equal(checks[0].checked, true);
    checks[0].click();
    checks[3].click();
    checks[2].click();
    assert.equal(checks[1].checked, true);
    assert.equal(checks[1].indeterminate, false);
    assert.equal(checks[1].disabled, false);
    family.onclick({ target: family });
    assert.equal(view.context.getCmfPulseSelectedPlatforms().length, 0);
    assert.equal(checks[0].disabled, false);
    checks[0].click();
    assert.equal(view.context.getCmfPulseSelectedPlatforms().length, 3);
    assert.ok(checks.every(check => check.checked && !check.indeterminate && !check.disabled));
    checks[0].click();
    assert.equal(view.context.getCmfPulseSelectedPlatforms().length, 0);
    picker.onclick({ target: picker });
    assert.equal(view.context.getCmfPulseSelectedPlatforms().length, 3);
    picker.onclick({ target: family });
    assert.equal(view.context.getCmfPulseSelectedPlatforms().length, 3);
    picker.onclick({ target: picker });
    assert.equal(view.context.getCmfPulseSelectedPlatforms().length, 0);
    const state = view.context.getCmfPulseFeatureState('ppt');
    checks[2].click();
    state.busy = true;
    view.context.syncCmfPulsePlatformSelection();
    assert.ok(checks.every(check => check.disabled));
    checks[0].click();
    checks[1].click();
    checks[2].click();
    family.onclick({ target: family });
    picker.onclick({ target: picker });
    assert.deepEqual(Array.from(view.context.getCmfPulseSelectedPlatforms(), item => item.label), ['NVL-H']);
    state.busy = false;
    view.context.syncCmfPulsePlatformSelection();
    assert.ok(checks.every(check => !check.disabled));
    const panel = source.slice(source.indexOf('<section id="cmfPulsePanel_ppt"'), source.indexOf('<section id="cmfPulsePanel_trend"'));
    assert.match(panel, /class="cmf-pulse-platform-area"/);
    assert.match(panel, /id="cmfPulsePlatformSelector"/);
    assert.doesNotMatch(panel, /cmfPulseMessages_ppt|cmf-pulse-msg/);
    assert.doesNotMatch(source, /cmfPulseInputExamples|cmf-pulse-input-example/);
    assert.match(source, /\.cmf-pulse-platform-check input:indeterminate\s*\{[^}]*appearance:\s*none/);
    assert.match(source, /\.cmf-pulse-platform-selector \.cmf-pulse-platform-check:has\(input:indeterminate\)\s*\{[^}]*background:\s*transparent;[^}]*opacity:\s*0\.65/);
});

test('Pulse PPT Generate replaces the textbox, remains gray without selections, and preserves General and Trend drafts', async () => {
    const view = createPulseConversation();
    view.context.getCmfPulseFeatureState('ppt').selectedPlatforms = [];
    const input = view.element('cmfPulseInput');
    const button = view.element('cmfPulseSubmitBtn');
    input.value = 'General draft';
    view.context.setCmfPulseFeature('ppt');
    assert.equal(input.hidden, true);
    assert.equal(button.hidden, false);
    assert.equal(button.disabled, true);
    await view.context.sendCmfPulsePrompt('This must not bypass selection');
    assert.equal(view.requests.length, 0);
    view.element('cmfPulsePlatformSelector').querySelectorAll()[2].click();
    assert.equal(button.disabled, false);
    assert.equal(view.requests.length, 0);
    view.context.setCmfPulseFeature('general');
    assert.equal(input.hidden, false);
    assert.equal(input.value, 'General draft');
    view.context.setCmfPulseFeature('trend');
    input.value = 'Trend draft';
    view.context.setCmfPulseFeature('ppt');
    assert.equal(button.disabled, false);
    view.context.setCmfPulseFeature('trend');
    assert.equal(input.value, 'Trend draft');
    assert.equal(input.hidden, false);
    assert.match(source, /\.cmf-pulse-submit-btn\[data-feature="ppt"\]:disabled\s*\{[^}]*background:\s*#e5e7eb/);
    assert.match(source, /\.cmf-pulse-submit-btn\[data-feature="ppt"\]\s*\{[^}]*width:\s*100%/);
    assert.match(source, /\.cmf-pulse-input-shell \.cmf-pulse-input\[hidden\]\s*\{\s*display:\s*none/);
});

test('Pulse PPT selections submit only on Generate, keep chosen tables, and lock against duplicate requests', async () => {
    const view = createPulseConversation();
    view.context.getCmfPulseFeatureState('ppt').selectedPlatforms = [];
    view.context.setCmfPulseFeature('ppt');
    const checks = view.element('cmfPulsePlatformSelector').querySelectorAll();
    checks[0].click();
    view.content[0].checked = false;
    assert.equal(view.requests.length, 0);
    const work = view.context.sendCmfPulsePrompt();
    assert.equal(view.requests[0].url, 'CMF_Web_portal.aspx/GeneratePulsePowerPoint');
    assert.deepEqual(view.requests[0].payload, { selectedPlatforms: ['NVL-H', 'NVL-Hx', 'PTL'], contentSections: ['design_summary', 'open_cmf_issues', 'pending_cmf_review'] });
    assert.ok(checks.every(check => check.disabled));
    assert.equal(view.element('cmfPulseSubmitBtn').disabled, true);
    checks[0].click();
    await view.context.sendCmfPulsePrompt();
    assert.equal(view.requests.length, 1);
    view.context.setCmfPulseFeature('general');
    assert.equal(view.element('cmfPulseSubmitBtn').disabled, false);
    view.complete(0, { Success: true, HasPptx: true, PptxUrl: 'report.pptx' });
    await work;
    view.context.setCmfPulseFeature('ppt');
    assert.equal(view.context.getCmfPulseSelectedPlatforms().length, 3);
    assert.ok(checks.every(check => !check.disabled));
    assert.equal(view.element('cmfPulseSubmitBtn').disabled, false);
});

test('Pulse PPT Select all sends more than six exact platforms without conversation history', async () => {
    const view = createPulseConversation();
    view.context.getCmfPulseFeatureState('ppt').selectedPlatforms = [];
    for (let index = 0; index < 8; index++) view.platforms.push({ getAttribute: () => 'table' + index, querySelector: () => ({ textContent: 'ARL-' + index }) });
    view.context.getCmfPulseFeatureState('ppt').history.push({ Role: 'user', Text: 'Unrelated prior platform' });
    view.context.setCmfPulseFeature('ppt');
    view.element('cmfPulsePlatformSelector').querySelectorAll()[0].click();
    const work = view.context.sendCmfPulsePrompt();
    assert.equal(view.requests[0].payload.selectedPlatforms.length, 11);
    assert.equal('history' in view.requests[0].payload, false);
    assert.equal('platform' in view.requests[0].payload, false);
    view.complete(0, { Success: true, HasPptx: true, PptxUrl: 'all.pptx' });
    await work;
});

test('Pulse PPT failed generation preserves selected platforms and permits a retry without a hidden draft', async () => {
    const view = createPulseConversation();
    view.context.setCmfPulseFeature('ppt');
    const input = view.element('cmfPulseInput');
    const button = view.element('cmfPulseSubmitBtn');
    const work = view.context.sendCmfPulsePrompt();
    const message = 'PowerPoint generation could not complete.';
    view.complete(0, { Success: false, UnsupportedRequest: true, Message: message });
    await work;
    assert.equal(input.value, '');
    assert.equal(input.hidden, true);
    assert.equal(view.messages.at(-1).text, message);
    assert.equal(view.messages.at(-1).feature, 'ppt');
    assert.equal(view.messages.at(-1).isWarning, true);
    assert.equal(view.messages.filter(item => item.isWarning).length, 1);
    assert.equal(button.hidden, false);
    assert.equal(button.disabled, false);
    assert.equal(view.context.getCmfPulseFeatureState('ppt').history.length, 0);
    assert.ok(!view.messages.some(item => item.pptxUrl));
    view.context.setCmfPulseFeature('general');
    assert.equal(button.disabled, false);
    view.context.setCmfPulseFeature('ppt');
    assert.equal(button.disabled, false);
    const retry = view.context.sendCmfPulsePrompt();
    assert.deepEqual(view.requests[1].payload.selectedPlatforms, ['NVL-H']);
    view.complete(1, { Success: true, HasPptx: true, PptxUrl: 'report.pptx' });
    await retry;
    assert.equal(view.messages.at(-1).pptxUrl, 'report.pptx');
    assert.ok(!view.messages.at(-1).isWarning);
    assert.doesNotMatch(source, /cmfPulseRequestFeedback|cmf-pulse-request-feedback|syncCmfPulseRequestFeedback/);
});

test('Pulse PPT failure replies preserve platform choices and stay isolated from other feature drafts', async () => {
    for (const leavePpt of [false, true]) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature('ppt');
        const work = view.context.sendCmfPulsePrompt();
        if (leavePpt) view.context.setCmfPulseFeature('general');
        view.element('cmfPulseInput').value = 'Newer draft';
        const message = 'Unsupported PPT request: <img src=x onerror=alert(1)> No report was generated.';
        view.complete(0, { Success: false, UnsupportedRequest: true, Message: message });
        await work;
        assert.equal(view.element('cmfPulseInput').value, 'Newer draft');
        assert.equal(view.messages.at(-1).feature, 'ppt');
        assert.equal(view.messages.at(-1).text, message);
        assert.equal(view.messages.at(-1).isWarning, true);
        if (leavePpt) {
            view.context.setCmfPulseFeature('ppt');
            assert.equal(view.element('cmfPulseInput').value, '');
        }
        assert.deepEqual(Array.from(view.context.getCmfPulseSelectedPlatforms(), item => item.table), ['NVL-H']);
    }
    const backend = fs.readFileSync(path.join(__dirname, '..', '..', 'App_Code', 'CmfGlobalAssistantService.cs'), 'utf8');
    const process = backend.slice(backend.indexOf('public static CmfGlobalAssistantResponse ProcessQuery('));
    assert.ok(process.indexOf('GetPortalPptRequestError(cleanPrompt)') < process.indexOf('LoadDatabaseSnapshots('));
    assert.match(process, /Success = false, UnsupportedRequest = true, Message = requestError/);
});

test('Pulse PPT selector handles empty, single-platform and unavailable platform catalogs', () => {
    const view = createPulseFeatures();
    view.context.setCmfPulseFeature('ppt');
    assert.equal(view.context.getCmfPulsePptPlatforms().length, 0);
    assert.equal(view.element('cmfPulseSubmitBtn').disabled, true);
    view.platforms.push({ getAttribute: () => 'only', querySelector: () => ({ textContent: ' WCL ' }), getClientRects: () => [{}] });
    view.context.syncCmfPulseComposer();
    view.element('cmfPulsePlatformSelector').querySelectorAll()[0].click();
    assert.equal(view.context.getCmfPulseSelectedPlatforms()[0].label, 'WCL');
    view.platforms[0].disabled = true;
    view.context.syncCmfPulseComposer();
    assert.equal(view.context.getCmfPulseSelectedPlatforms().length, 0);
    assert.equal(view.element('cmfPulseSubmitBtn').disabled, true);
});

test('Pulse Trend suggestions submit their prompt and collapse the suggestion menu', async () => {
    for (const prompt of ['Plot current platform CMF pending, approved, incomplete and duplicate counts', 'Compare NVL-H vs NVL-S CMF pending, approved, incomplete and duplicate counts']) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature('trend');
        const menu = { open: true };
        view.element('cmfPulsePanel_trend').querySelectorAll = () => [menu];
        const work = view.context.sendCmfPulseSuggestion(prompt);
        assert.equal(view.requests[0].payload.prompt, 'Create a trend graph for this request: ' + prompt);
        assert.match(view.requests[0].url, /AskPortalTrendGraph$/);
        assert.equal(menu.open, false);
        view.complete(0, { Success: true, Answer: 'Requested chart analysis' });
        await work;
    }
});

test('Pulse removed General and PPT suggestion paths cannot submit or change drafts and selections', async () => {
    for (const feature of ['general', 'ppt']) {
        const view = createPulseConversation();
        view.content.forEach(checkbox => { checkbox.checked = checkbox.value === 'design_summary'; });
        view.context.setCmfPulseFeature(feature);
        view.element('cmfPulseInput').value = 'Current draft';
        view.context.getCmfPulseFeatureState(feature).draft = 'Current draft';
        await view.context.sendCmfPulseSuggestion('Obsolete shortcut');
        assert.equal(view.requests.length, 0);
        assert.equal(view.element('cmfPulseInput').value, 'Current draft');
        assert.equal(view.context.getCmfPulseFeatureState(feature).draft, 'Current draft');
        assert.deepEqual(Array.from(view.context.getCmfPulseSelectedContent()), ['design_summary']);
    }
});

test('Pulse Trend suggestions block duplicate requests without changing the active draft or PPT choices', async () => {
    const view = createPulseConversation();
    view.content.forEach(checkbox => { checkbox.checked = checkbox.value === 'design_summary'; });
    view.context.setCmfPulseFeature('trend');
    const work = view.context.sendCmfPulseSuggestion('Compare NVL-H vs NVL-S CMF status counts');
    const menu = { open: true };
    view.element('cmfPulsePanel_trend').querySelectorAll = () => [menu];
    view.element('cmfPulseInput').value = 'Current draft';
    await view.context.sendCmfPulseSuggestion('Replace the current query');
    assert.equal(view.requests.length, 1);
    assert.equal(view.element('cmfPulseInput').value, 'Current draft');
    assert.equal(menu.open, true);
    assert.deepEqual(Array.from(view.context.getCmfPulseSelectedContent()), ['design_summary']);
    view.complete(0, { Success: true, Answer: 'Requested chart analysis' });
    await work;
});

test('Pulse feature tabs request checked PPT content only and never leak selections into other views', async () => {
    for (const feature of ['general', 'ppt', 'trend']) {
        const view = createPulseConversation();
        let contextReads = 0;
        view.context.collectLiveDashboardContext = () => { contextReads++; return 'Trend browser context'; };
        view.context.setCmfPulseFeature(feature);
        view.content.forEach(checkbox => { checkbox.checked = ['open_cmf_issues', 'design_summary'].includes(checkbox.value); });
        const work = view.context.sendCmfPulsePrompt('Compare NVL-H and NVL-S');
        const request = view.requests[0].payload;
        assert.deepEqual(request.contentSections, feature === 'ppt' ? ['design_summary', 'open_cmf_issues'] : feature === 'trend' ? null : undefined);
        assert.equal(contextReads, feature === 'trend' ? 1 : 0);
        if (feature === 'general') assert.deepEqual(Object.keys(request).sort(), ['activeTab', 'history', 'platform', 'prompt']);
        if (feature === 'trend') assert.equal(request.dashboardContext, 'Trend browser context');
        assert.equal('templateId' in request, false);
        if (feature === 'ppt') assert.deepEqual(request.selectedPlatforms, ['NVL-H']);
        else if (feature === 'trend') assert.match(request.prompt, /^Create a trend graph/);
        else assert.equal(request.prompt, 'Compare NVL-H and NVL-S');
        assert.match(view.requests[0].url, feature === 'ppt' ? /GeneratePulsePowerPoint$/ : feature === 'trend' ? /AskPortalTrendGraph$/ : /AskGlobalPortalAssistant$/);
        view.complete(0, { Success: true, Answer: feature + ' answer' });
        await work;
        assert.equal(view.messages.at(-1).feature, feature);
        assert.equal(view.context.getCmfPulseFeatureState(feature).history.length, feature === 'ppt' ? 0 : 2);
    }
});

test('Pulse PPT content requests suppress extra AI answers and graph previews, including older server responses', async () => {
    for (const feature of ['ppt', 'general']) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature(feature);
        const work = view.context.sendCmfPulsePrompt('Create a PowerPoint');
        view.complete(0, { Success: true, Answer: 'Unwanted report preview', HasChart: true, Chart: { Categories: ['NVL-H'] }, HasPptx: true, PptxUrl: 'report.pptx', SlideCount: 6 });
        await work;
        assert.equal(view.messages.at(-1).text, '');
        assert.equal(view.messages.at(-1).chart, null);
        assert.equal(view.messages.at(-1).pptxUrl, 'report.pptx');
        assert.equal(view.messages.at(-1).slideCount, 6);
        assert.equal(view.messages.at(-1).feedbackPrompt, '');
        assert.equal(view.messages.at(-1).feedbackScope, '');
        const history = view.context.getCmfPulseFeatureState(feature).history;
        if (feature === 'ppt') assert.equal(history.length, 0);
        else assert.equal(history.at(-1).Text, '');
    }
});

test('Pulse feature tabs preserve text answers but allow charts only in Trend Graph', async () => {
    for (const feature of ['general', 'trend']) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature(feature);
        const work = view.context.sendCmfPulsePrompt('Compare the platforms');
        const chart = { Categories: ['NVL-H'] };
        view.complete(0, { Success: true, Answer: 'Requested analysis', HasChart: true, Chart: chart });
        await work;
        assert.equal(view.messages.at(-1).text, 'Requested analysis');
        assert.equal(view.messages.at(-1).chart, feature === 'trend' ? chart : null);
        assert.equal(view.messages.at(-1).feedbackPrompt, 'Compare the platforms');
        assert.equal(view.context.getCmfPulseFeatureState(feature).history.at(-1).Text, 'Requested analysis');
    }
});

test('Pulse visual generation belongs to the dedicated Trend Graph route, never General Query', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const start = server.indexOf('public static CmfGlobalAssistantResponse AskGlobalPortalAssistant(');
    const trend = server.indexOf('public static CmfGlobalAssistantResponse AskPortalTrendGraph(', start);
    const general = server.slice(start, trend);
    assert.ok(start >= 0 && trend > start);
    assert.match(general, /AskGlobalPortalAssistant\(string prompt, string platform, string activeTab, List<CmfGlobalAssistantTurn> history\)/);
    assert.doesNotMatch(general, /StartsWith|ProcessTrendGraph|CmfGlobalAssistantService\.ProcessQuery/);
    assert.match(server.slice(trend), /CmfGeneralQueryService\.ProcessTrendGraph\(/);
    assert.match(source, /if \(feature === 'trend' && chartPayload/);
});

test('Pulse PPT content backend skips graph generation and limits AI work to selected deck highlights', () => {
    const backend = fs.readFileSync(path.join(__dirname, '..', '..', 'App_Code', 'CmfGlobalAssistantService.cs'), 'utf8');
    const chartPolicy = backend.match(/bool showChart = ([^;]+);/)[1];
    const answerPolicy = backend.match(/bool needsAiAnswer = ([^;]+);/)[1].replace(/\.Contains\(/g, '.includes(');
    for (const wantsPptx of [false, true]) {
        for (const selectedContent of [null, ['kpis'], ['highlights'], ['component_summary', 'design_summary'], ['open_cmf_issues', 'implemented_cmf_issues', 'pending_cmf_review']]) {
            const context = vm.createContext({ wantsPptx, selectedContent, wantsSpecificIssueDetails: false, cleanPrompt: '', platformMetrics: { Count: 2 }, wantsComponentFocus: false, WantsVisualChart: () => true });
            assert.equal(vm.runInContext(chartPolicy, context), !wantsPptx);
            assert.equal(vm.runInContext(answerPolicy, context), !wantsPptx || selectedContent === null || selectedContent.includes('highlights'));
        }
    }
    assert.match(backend, /Answer = wantsPptx \? string\.Empty : aiAnswer/);
    assert.match(backend, /return wantsPptx \? string\.Empty : BuildDeterministicExecutiveSummary\(/);
    assert.match(backend, /string pulseLearnedFeedback = wantsPptx \? string\.Empty : CmfFeedbackMemoryService\.BuildPulseFewShotFeedbackContext\(/);
    assert.doesNotMatch(backend, /aiAnswer = [^;]*PowerPoint ready:/);
});

test('Pulse PPT content sample-table choices use authoritative portal sources and actual continuation counts', () => {
    const backend = fs.readFileSync(path.join(__dirname, '..', '..', 'App_Code', 'CmfGlobalAssistantService.cs'), 'utf8');
    const pageBackend = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const start = pageBackend.indexOf('private static List<CmfExecutiveDataSection> BuildPulsePortalTableSections(');
    const provider = pageBackend.slice(start, pageBackend.indexOf('[WebMethod]', start));
    assert.ok(start > 0);
    const pptStart = pageBackend.indexOf('public static CmfGlobalAssistantResponse GeneratePulsePowerPoint(');
    assert.ok(pptStart > 0 && pptStart < start);
    assert.match(pageBackend.slice(pptStart, start), /contentSections, BuildPulsePortalTableSections, selectedPlatforms\)/);
    assert.match(provider, /portal\.BuildHomeDashboardSnapshot\(table\)/);
    assert.match(provider, /snapshot\.ComponentSummary : snapshot\.DesignSummary/);
    assert.match(provider, /GetSummaryCardIssueLinks\(metric, "ingredient", table, true, false\)/);
    assert.match(provider, /foreach \(string metric in new\[\] \{ "open", "implemented" \}\)/);
    assert.match(provider, /issueIds\.Distinct\(StringComparer\.OrdinalIgnoreCase\)/);
    assert.match(provider, /implementedIds\.Contains\(sightingId\) \? "FFFF00" : hasLos \? "FFC000" : "FF0000"/);
    assert.match(provider, /row\["Los"\][^;]+"yes", StringComparison\.OrdinalIgnoreCase/);
    assert.match(provider, /section\.MaxColumnsPerSlide = 10/);
    assert.deepEqual(provider.match(/string\[\] fields = \{ ([^}]+) \}/)[1].match(/"[^"]+"/g).map(field => JSON.parse(field)),
        ['SightingID', 'PromotedID', 'DaysOpen', 'CustomerDetail', 'ImageFreeze', 'DuplicateDetails', 'Title', 'Component', 'RvpRepro', 'Status']);
    assert.match(provider, /values\[5\] = HttpUtility\.HtmlDecode\(values\[5\]\)/);
    assert.match(provider, /GetSummaryMetricIssueDetailsData\(ids, true, false, table, cmfStatusOnly: true\)/);
    assert.match(provider, /GetDashboardDateFilter\(\)\.BuildPendingPredicate\("d"\)/);
    assert.match(provider, /PlatformKey = table, ContentKey = key/);
    assert.match(provider, /section\.Headers = content\.Lines\("headers\.portal_pending"\)\.Take\(14\)\.ToList\(\)/);
    assert.match(provider, /SELECT CAST\(d\.cp_id AS VARCHAR\(64\)\), d\.title, d\.customer_detail, d\.component, d\.component_group, /);
    assert.match(provider, /a\.idst, d\.customer_owner, a\.repro_on_rvp, d\.reproducibility, d\.date_cmf_ask, /);
    assert.match(provider, /d\.cmf_request, d\.why_cmf_change, /);
    const pendingSql = [...provider.matchAll(/"(?:[^"\\]|\\.)*"/g)].map(match => JSON.parse(match[0])).join(' ');
    const reasonPattern = /CASE\s+WHEN d\.cmf_request = 'cmf_ask'[\s\S]*?END AS pending_reason/;
    const gridSource = pageBackend.slice(pageBackend.indexOf('private void BindGridView_cmf_pending()'));
    const expectedReason = gridSource.match(reasonPattern);
    const exportedReason = pendingSql.match(reasonPattern);
    assert.ok(expectedReason && exportedReason, 'Both the grid and PPT must calculate Pending Reason.');
    assert.equal(exportedReason[0].replace(/\s+/g, ' '), expectedReason[0].replace(/\s+/g, ' '));
    assert.match(pendingSql, /END AS pending_reason, d\.impact FROM /);
    assert.doesNotMatch(provider, /\bd\.reason\b/);
    assert.match(provider, /" LEFT JOIN " \+ table \+ " AS a ON a\.cp_id = d\.cp_id"/);
    assert.match(provider, /ISNULL\(d\.status, ''\)\)\)\) NOT IN \('complete', 'rejected'\)/);
    assert.match(provider, /Enumerable\.Range\(0, 14\)\.Select\(index => ReadString\(reader, index\)\)/);
    assert.doesNotMatch(provider, /\bTOP\s+\d+|section\.Rows[^;]*\.Take\(/);
    assert.match(backend, /slideCount = CmfExecutivePptxService\.GetSlideCount\(deckSpec\)/);
});

test('Pulse PPT downloads use the private one-time session handler instead of public static files', () => {
    const root = path.join(__dirname, '..', '..');
    const backend = fs.readFileSync(path.join(root, 'App_Code', 'CmfGlobalAssistantService.cs'), 'utf8');
    assert.match(backend, /string outputDir = CmfPptxDownloadHandler\.ResolveReportsDirectory\(\)/);
    assert.match(backend, /pptxFileName = BuildPptxDownloadFileName\(platformLabels, deckSpec\.GeneratedAt\.Value\)/);
    assert.match(backend, /CmfPptxDownloadHandler\.RegisterDownload\(System\.Web\.HttpContext\.Current, generatedPptxPath, outputDir, pptxFileName\)/);
    assert.doesNotMatch(backend, /Content\/generated-reports/);
    assert.match(fs.readFileSync(path.join(root, 'CmfPptxDownload.ashx'), 'utf8'), /Class="CmfPptxDownloadHandler"/);
    assert.match(fs.readFileSync(path.join(root, '.gitignore'), 'utf8'), /^App_Data\/ask-cmf-pulse\/generated-reports\/$/m);
});

test('Pulse PPT content status uses only cmf_status while legacy drill-down defaults stay unchanged', () => {
    const pageBackend = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const start = pageBackend.indexOf('private DataTable GetSummaryMetricIssueDetailsData(');
    const method = pageBackend.slice(start, pageBackend.indexOf('private void BindSummaryMetricIssues(', start));
    assert.ok(start > 0);
    assert.match(method, /bool cmfStatusOnly = false\)/);
    assert.match(method, /string statusFieldSql = cmfStatusOnly\s*\? "issue_src\.cmf_status"\s*:\s*preferCmfStatus/);
    assert.match(method, /" \+ statusFieldSql \+ @" AS Status/);
    const strictExpression = method.match(/string statusFieldSql = cmfStatusOnly\s*\? "([^"]+)"/)[1];
    assert.equal(strictExpression, 'issue_src.cmf_status');
    assert.doesNotMatch(strictExpression, /ISNULL|COALESCE|NULLIF|issue_src\.status|N\/A/);
});

test('Pulse Markdown preserves full replies, supports tables and sanitizes generated HTML', () => {
    const definition = source.match(/        function renderCmfPulseMessageText\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    const text = '| Bucket | Count |\n|---|---|\n' + Array.from({ length: 16 }, (_, index) => '| Row ' + index + ' | 1 |').join('\n')
        + '\n\n| Ingredient | Count |\n|---|---|\n| BIOS | 1 |\n\nClosing explanation after both tables.';
    const context = vm.createContext({ marked: { parse(value, options) {
        assert.equal(value, text);
        assert.equal(options.gfm, true);
        return '<table><tbody><tr><td>Row 15</td></tr></tbody></table><p>Closing explanation after both tables.</p>';
    } }, DOMPurify: { sanitize(html, options) {
        for (const tag of ['table', 'thead', 'tbody', 'tr', 'th', 'td']) assert.ok(options.ALLOWED_TAGS.includes(tag));
        assert.ok(!options.ALLOWED_TAGS.includes('script') && !options.ALLOWED_TAGS.includes('img'));
        assert.ok(!options.ALLOWED_ATTR.includes('onclick') && !options.ALLOWED_ATTR.includes('style'));
        return html;
    } } });
    vm.runInContext(definition[0], context);
    const html = context.renderCmfPulseMessageText(text);
    assert.match(html, /cmf-pulse-markdown/);
    assert.match(html, /<table>/);
    assert.match(html, /Row 15/);
    assert.match(html, /Closing explanation after both tables/);
    context.escapeHtml = value => value.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
    delete context.marked;
    const fallback = context.renderCmfPulseMessageText('<img src=x onerror=alert(1)>\n' + text);
    assert.match(fallback, /cmf-pulse-plain-text/);
    assert.match(fallback, /&lt;img/);
    assert.doesNotMatch(fallback, /<img/);
    assert.match(fallback, /Row 15/);
    assert.match(fallback, /Closing explanation after both tables/);
});

test('Pulse unsupported replies use a caution icon and muted yellow box without interpreting the reason as markup', () => {
    const definition = source.match(/        function appendCmfPulseMessage\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    const view = createPulseFeatures();
    view.context.document.createElement = tag => ({ tagName: tag.toUpperCase(), attributes: {}, children: [],
        setAttribute(name, value) { this.attributes[name] = value; }, appendChild(child) { this.children.push(child); } });
    view.context.renderCmfPulseMessageText = text => 'Normal: ' + text;
    vm.runInContext(definition[0], view.context);
    const reason = 'Unsupported PPT request: <img src=x onerror=alert(1)> No report was generated.';
    const warning = view.context.appendCmfPulseMessage('assistant', reason, null, '', '', '', '', 'trend', null, true);
    assert.equal(warning.className, 'cmf-pulse-msg is-warning');
    assert.equal(warning.innerHTML, undefined);
    assert.equal(warning.children.length, 2);
    assert.equal(warning.children[0].tagName, 'I');
    assert.equal(warning.children[0].className, 'fas fa-exclamation-triangle cmf-pulse-warning-icon');
    assert.equal(warning.children[0].attributes['aria-hidden'], 'true');
    assert.equal(warning.children[1].tagName, 'SPAN');
    assert.equal(warning.children[1].textContent, reason);
    assert.equal(warning.children[1].innerHTML, undefined);
    const normal = view.context.appendCmfPulseMessage('assistant', 'A normal reply', null, '', '', '', '', 'general');
    assert.equal(normal.className, 'cmf-pulse-msg');
    assert.equal(normal.innerHTML, 'Normal: A normal reply');
    assert.equal(normal.children.length, 0);
    const fallback = view.context.appendCmfPulseMessage('assistant', '', null, '', '', '', '', 'trend', null, true);
    assert.equal(fallback.children[1].textContent, 'Unsupported request. Enter platform names, select tables using the checkboxes, and generate a PowerPoint report.');
    assert.match(source, /\.cmf-pulse-drawer \.cmf-pulse-msg\.is-warning\s*\{[^}]*border:\s*1px solid #d8c780;[^}]*border-radius:\s*6px;[^}]*background:\s*#f4edcf;[^}]*color:\s*#5c512b;/);
});

function createPulsePptxDownload(fetchDownload, featureView, withLabel) {
    const definition = source.match(/        function prepareCmfPulsePptxDownload\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    const listeners = {};
    const attributes = {};
    const revoked = [];
    const blobs = [];
    let observeRemoval;
    let disconnected = false;
    let downloads = 0;
    let removed = 0;
    const label = withLabel ? { textContent: 'Download PPTX' } : null;
    const link = {
        textContent: 'Download PPTX', href: 'CmfPptxDownload.ashx?token=report',
        children: label ? [{ className: 'fas fa-download' }, label] : [],
        querySelector() { return label; },
        setAttribute(name, value) { attributes[name] = value; },
        removeAttribute(name) { delete attributes[name]; },
        addEventListener(name, callback) { listeners[name] = callback; },
        click() {
            let prevented = false;
            listeners.click({ preventDefault() { prevented = true; } });
            if (!prevented) downloads++;
        }
    };
    const card = { isConnected: true, querySelector() { return link; } };
    const context = vm.createContext({
        document: { body: {} }, fetch: fetchDownload, AbortController,
        URL: {
            createObjectURL(blob) { blobs.push(blob); return 'blob:report'; },
            revokeObjectURL(url) { revoked.push(url); }
        },
        MutationObserver: class {
            constructor(callback) { observeRemoval = callback; }
            observe() {}
            disconnect() { disconnected = true; }
        }
    });
    vm.runInContext(definition[0], context);
    context.prepareCmfPulsePptxDownload(card, link.href);
    if (featureView) {
        const message = { parentNode: { removeChild(target) {
            assert.equal(target, message);
            removed++;
            card.isConnected = false;
            delete message.parentNode;
        } } };
        featureView.context.getCmfPulseFeatureState('ppt').pptDownloads.push({ card, message });
    }
    return { card, link, label, attributes, revoked, blobs,
        observeRemoval() { observeRemoval(); },
        get downloads() { return downloads; },
        get removed() { return removed; },
        get disconnected() { return disconnected; }
    };
}

test('Pulse PPT links download repeatedly from browser memory while their chat cards remain', async () => {
    const bytes = new Blob(['PK report bytes']);
    let requests = 0;
    const view = createPulsePptxDownload(async (url, options) => {
        requests++;
        assert.equal(url, 'CmfPptxDownload.ashx?token=report');
        assert.equal(options.credentials, 'same-origin');
        assert.equal(options.cache, 'no-store');
        return { ok: true, blob: async () => bytes };
    });
    assert.equal(view.attributes['aria-busy'], 'true');
    view.link.click();
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(view.downloads, 1);
    assert.equal(view.link.href, 'blob:report');
    assert.equal(view.attributes['aria-busy'], undefined);
    assert.equal(view.blobs[0], bytes);
    view.observeRemoval();
    view.link.click();
    view.link.click();
    assert.equal(view.downloads, 3);
    assert.equal(requests, 1);
    assert.deepEqual(view.revoked, []);
    view.card.isConnected = false;
    view.observeRemoval();
    assert.deepEqual(view.revoked, ['blob:report']);
    assert.equal(view.disconnected, true);
    view.link.click();
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(view.downloads, 3);
    assert.equal(requests, 1);
});

test('Pulse PPT links retry failed preparation without navigating to a consumed server URL', async () => {
    let requests = 0;
    const view = createPulsePptxDownload(async () => {
        requests++;
        return requests === 1 ? { ok: false } : { ok: true, blob: async () => new Blob(['retry']) };
    });
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(view.link.textContent, 'Retry Download PPTX');
    assert.equal(view.downloads, 0);
    view.link.click();
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(requests, 2);
    assert.equal(view.downloads, 1);
    assert.equal(view.link.textContent, 'Download PPTX');
});

test('Pulse PPT action labels preserve their download icon during preparation, retry and readiness', async () => {
    let complete;
    const view = createPulsePptxDownload(() => new Promise(resolve => { complete = resolve; }), null, true);
    const icon = view.link.children[0];
    assert.equal(view.label.textContent, 'Preparing PPTX...');
    complete({ ok: false });
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(view.label.textContent, 'Retry Download PPTX');
    view.link.click();
    assert.equal(view.label.textContent, 'Preparing PPTX...');
    complete({ ok: true, blob: async () => new Blob(['ready']) });
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(view.label.textContent, 'Download PPTX');
    assert.equal(view.link.children[0], icon);
    assert.equal(icon.className, 'fas fa-download');
    assert.equal(view.downloads, 1);
});

test('Pulse PPT preparation is cancelled and never retains a blob after its chat card is removed', async () => {
    let complete;
    let signal;
    const view = createPulsePptxDownload((url, options) => {
        signal = options.signal;
        return new Promise(resolve => { complete = resolve; });
    });
    view.card.isConnected = false;
    view.observeRemoval();
    assert.equal(signal.aborted, true);
    complete({ ok: true, blob: async () => new Blob(['removed']) });
    await new Promise(resolve => setImmediate(resolve));
    assert.deepEqual(view.blobs, []);
    assert.equal(view.downloads, 0);
});

test('Pulse PPT downloads survive unchanged selections and tabs but expire on platform, content or catalog changes', async () => {
    const changes = {
        leaf(view) { view.element('cmfPulsePlatformSelector').querySelectorAll().find(check => check._platformTables.length === 1 && check._platformTables[0] === 'NVL-H').click(); },
        family(view) { view.element('cmfPulsePlatformSelector').querySelectorAll().find(check => check._platformTables.length === 2).click(); },
        all(view) { view.element('cmfPulsePlatformSelector').querySelectorAll()[0].click(); },
        content(view) { view.content[0].checked = false; view.context.updateCmfPulseContentSelection(); },
        contentSet(view) { view.content.forEach(check => { check.checked = check.value === 'design_summary'; }); view.context.updateCmfPulseContentSelection(); },
        catalog(view) { view.platforms[0].disabled = true; view.context.syncCmfPulseComposer(); }
    };
    for (const [name, change] of Object.entries(changes)) {
        const view = createPulseConversation();
        const state = view.context.getCmfPulseFeatureState('ppt');
        state.selectedPlatforms = ['NVL-H', 'NVL-Hx'];
        view.context.setCmfPulseFeature('ppt');
        let requests = 0;
        const download = createPulsePptxDownload(async () => {
            requests++;
            return { ok: true, blob: async () => new Blob([name]) };
        }, view);
        await new Promise(resolve => setImmediate(resolve));
        state.selectedPlatforms.reverse();
        view.content.reverse();
        view.context.syncCmfPulseComposer();
        view.context.setCmfPulseFeature('general');
        view.context.setCmfPulseFeature('trend');
        view.context.setCmfPulseFeature('ppt');
        state.busy = true;
        view.context.syncCmfPulseComposer();
        view.element('cmfPulsePlatformSelector').querySelectorAll()[0].click();
        await view.context.sendCmfPulsePrompt();
        state.busy = false;
        view.context.syncCmfPulseComposer();
        download.link.click();
        download.link.click();
        assert.equal(download.downloads, 2, name);
        assert.equal(download.removed, 0, name);
        assert.deepEqual(download.revoked, [], name);
        change(view);
        const changedPlatforms = Array.from(state.selectedPlatforms);
        const changedContent = view.content.map(check => check.checked);
        assert.equal(download.removed, 1, name);
        assert.equal(download.disconnected, true, name);
        assert.deepEqual(download.revoked, ['blob:report'], name);
        view.context.syncCmfPulseComposer();
        assert.deepEqual(Array.from(state.selectedPlatforms), changedPlatforms, name);
        assert.deepEqual(view.content.map(check => check.checked), changedContent, name);
        state.selectedPlatforms = ['NVL-H', 'NVL-Hx'];
        view.platforms.forEach(platform => { platform.disabled = false; });
        view.content.forEach(check => { check.checked = true; });
        view.context.syncCmfPulseComposer();
        download.link.click();
        await new Promise(resolve => setImmediate(resolve));
        assert.equal(state.pptDownloads.length, 0, name);
        assert.equal(download.downloads, 2, name);
        assert.equal(requests, 1, name);
        assert.equal(view.requests.length, 0, name);
    }
});

test('Pulse PPT selection changes and close immediately abort pending preparation and prevent late blob retention', async () => {
    for (const action of ['selection', 'close']) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature('ppt');
        let complete;
        let signal;
        const download = createPulsePptxDownload((url, options) => {
            signal = options.signal;
            return new Promise(resolve => { complete = resolve; });
        }, view);
        view.context.syncCmfPulseSubmitButton();
        assert.equal(view.element('cmfPulseSubmitBtn').hidden, true);
        if (action === 'selection') {
            view.content[0].checked = false;
            view.context.updateCmfPulseContentSelection();
        } else view.context.resetCmfPulsePptDownload(true);
        assert.equal(signal.aborted, true, action);
        assert.equal(download.removed, 1, action);
        assert.equal(view.element('cmfPulseSubmitBtn').hidden, false, action);
        assert.equal(view.element('cmfPulseSubmitBtn').disabled, false, action);
        complete({ ok: true, blob: async () => new Blob(['stale']) });
        await new Promise(resolve => setImmediate(resolve));
        assert.deepEqual(download.blobs, [], action);
        assert.equal(download.downloads, 0, action);
    }
});

test('Pulse feedback is Trend-only; General Query has no feedback and PPT results use the action slot', () => {
    const definition = source.match(/        function appendCmfPulseMessage\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    for (const feature of ['ppt', 'general', 'trend']) {
        for (const pptxUrl of ['', 'report.pptx']) {
            const view = createPulseFeatures();
            const rendered = [];
            const container = view.element('cmfPulseMessages' + (feature === 'general' ? '' : '_' + feature));
            container.appendChild = message => rendered.push(message);
            if (feature !== 'ppt') view.context.document.createElement = tag => ({ tag, style: {}, innerHTML: '', children: [], appendChild(child) { this.children.push(child); } });
            view.context.renderCmfPulseMessageText = text => text;
            view.context.escapeHtml = text => String(text);
            const preparedDownloads = [];
            view.context.prepareCmfPulsePptxDownload = (card, url) => preparedDownloads.push({ card, url });
            vm.runInContext(definition[0], view.context);
            const message = view.context.appendCmfPulseMessage('assistant', 'Result', null, pptxUrl, 'report.pptx', 'Original request', 'NVL-H', feature, 6);
            if (feature === 'ppt') {
                const result = view.element('cmfPulsePptDownload');
                assert.equal(rendered.length, 0);
                assert.equal(result.children.length, pptxUrl ? 1 : 0);
                assert.equal(view.context.appendCmfPulseMessage('user', 'NVL-H', null, '', '', '', '', 'ppt'), null);
                assert.equal(view.context.window._cmfPulseFeedbackPrompts, undefined);
                if (pptxUrl) {
                    assert.equal(message.parentNode, result);
                    assert.equal(message.className, 'cmf-pulse-pptx-card');
                    assert.equal(message.querySelector('.cmf-pulse-pptx-meta').textContent, 'report.pptx (6 Slides)');
                    assert.equal(preparedDownloads[0].card, message);
                    assert.equal(preparedDownloads[0].url, pptxUrl);
                    assert.equal(view.context.getCmfPulseFeatureState('ppt').pptDownloads[0].card, message);
                    assert.equal(message.querySelector('.cmf-pulse-ppt-download-close').attributes['aria-label'], 'Close download and return to Generate');
                } else {
                    assert.equal(message, null);
                    assert.equal(view.element('cmfPulsePptStatus').textContent, 'Result');
                    assert.equal(view.element('cmfPulsePptStatus').hidden, false);
                }
                continue;
            }
            const feedback = message.children.filter(child => child.className === 'cmf-pulse-feedback-bar');
            const hasFeedback = feature === 'trend' && !pptxUrl;
            assert.equal(rendered.length, 1);
            assert.equal(feedback.length, hasFeedback ? 1 : 0);
            assert.equal(message.children.filter(child => child.className === 'cmf-pulse-pptx-card').length, pptxUrl ? 1 : 0);
            assert.equal(message.className.includes('is-pptx'), !!pptxUrl);
            if (pptxUrl) {
                const card = message.children.find(child => child.className === 'cmf-pulse-pptx-card');
                assert.equal(preparedDownloads.length, 1);
                assert.equal(preparedDownloads[0].card, card);
                assert.equal(preparedDownloads[0].url, pptxUrl);
                const downloads = view.context.getCmfPulseFeatureState('ppt').pptDownloads || [];
                assert.equal(downloads.length, feature === 'ppt' ? 1 : 0);
                if (feature === 'ppt') {
                    assert.equal(downloads[0].card, card);
                    assert.equal(downloads[0].message, message);
                }
                assert.match(card.innerHTML, /&#128202; PowerPoint Deck Ready<br/);
                assert.doesNotMatch(card.innerHTML, /Executive PowerPoint Deck Ready/);
            }
            if (!hasFeedback) {
                assert.equal(view.context.window._cmfPulseFeedbackPrompts, undefined);
                assert.equal(view.context.window._cmfPulseFeedbackSeq, undefined);
                assert.doesNotMatch(message.children.map(child => child.innerHTML).join(''), /submitCmfPulseFeedback|toggleCmfPulseFeedbackEditor|cmfPulseFb/);
            } else {
                assert.equal(view.context.window._cmfPulseFeedbackPrompts[1].prompt, 'Original request');
                assert.match(feedback[0].innerHTML, /submitCmfPulseFeedback\(1, true\)/);
            }
        }
    }
});

test('Pulse PPT generation replaces Generate with Download and X, restores Generate on close, and never creates chat or history', async () => {
    const view = createPulseConversation();
    const definition = source.match(/        function appendCmfPulseMessage\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    vm.runInContext(definition[0], view.context);
    let disposed = 0;
    view.context.prepareCmfPulsePptxDownload = card => { card._cmfPulseDisposeDownload = () => { disposed++; }; };
    view.context.setCmfPulseFeature('ppt');
    const selected = Array.from(view.context.getCmfPulseFeatureState('ppt').selectedPlatforms);
    const work = view.context.sendCmfPulsePrompt();
    assert.equal(view.element('cmfPulsePptStatus').textContent, 'Generating your PowerPoint report...');
    assert.equal(view.element('cmfPulseSubmitBtn').textContent, 'Working...');
    assert.equal(view.element('cmfPulsePptDownload').children.length, 0);
    view.complete(0, { Success: true, HasPptx: true, PptxUrl: 'deck.pptx', PptxFileName: 'NVL_CMFs_WW49.5.pptx', SlideCount: 23 });
    await work;
    const result = view.element('cmfPulsePptDownload');
    assert.equal(result.hidden, false);
    assert.equal(view.element('cmfPulseSubmitBtn').hidden, true);
    assert.equal(view.element('cmfPulsePptStatus').hidden, true);
    assert.equal(result.children.length, 1);
    assert.equal(result.querySelector('.cmf-pulse-pptx-meta').textContent, 'NVL_CMFs_WW49.5.pptx (23 Slides)');
    assert.equal(result.querySelector('.cmf-pulse-pptx-dl').attributes.download, 'NVL_CMFs_WW49.5.pptx');
    assert.equal(result.querySelector('.cmf-pulse-pptx-dl-label').textContent, 'Download PPTX');
    assert.equal(view.messages.length, 0);
    assert.equal(view.context.getCmfPulseFeatureState('ppt').history.length, 0);
    await view.context.sendCmfPulsePrompt();
    assert.equal(view.requests.length, 1);
    view.context.setCmfPulseFeature('general');
    assert.equal(result.hidden, true);
    assert.equal(view.element('cmfPulseSubmitBtn').hidden, false);
    view.context.setCmfPulseFeature('ppt');
    assert.equal(result.hidden, false);
    result.querySelector('.cmf-pulse-ppt-download-close').onclick();
    assert.equal(disposed, 1);
    assert.equal(result.hidden, true);
    assert.equal(result.children.length, 0);
    assert.equal(view.element('cmfPulseSubmitBtn').hidden, false);
    assert.equal(view.element('cmfPulseSubmitBtn').disabled, false);
    assert.equal(view.element('cmfPulseSubmitBtn').focused, true);
    assert.equal(view.element('cmfPulseSubmitBtn').textContent, 'Generate');
    assert.deepEqual(Array.from(view.context.getCmfPulseFeatureState('ppt').selectedPlatforms), selected);
    assert.ok(view.content.every(check => check.checked));
    const next = view.context.sendCmfPulsePrompt();
    assert.equal(view.requests.length, 2);
    view.complete(1, { Success: false, UnsupportedRequest: true, Message: '<img src=x> Invalid template' });
    await next;
    assert.equal(view.element('cmfPulsePptStatus').textContent, '<img src=x> Invalid template');
    assert.equal(view.element('cmfPulsePptStatus').className, 'cmf-pulse-ppt-status is-warning');
    assert.equal(view.element('cmfPulsePptStatus').innerHTML, undefined);
    assert.equal(view.element('cmfPulseSubmitBtn').hidden, false);
    assert.equal(view.element('cmfPulseSubmitBtn').disabled, false);
    assert.equal(view.messages.length, 0);
});

test('Pulse PPT content choices persist across tabs and freeze the submitted payload but discard results after a selection change', async () => {
    const view = createPulseConversation();
    view.content.forEach(checkbox => { checkbox.checked = ['open_cmf_issues', 'pending_cmf_review'].includes(checkbox.value); });
    view.context.setCmfPulseFeature('ppt');
    assert.doesNotMatch(source, /cmfPulseContentCount|cmf-pulse-content-count/);
    assert.deepEqual(Array.from(view.context.getCmfPulseSelectedContent()), ['open_cmf_issues', 'pending_cmf_review']);
    const work = view.context.sendCmfPulsePrompt('Report on NVL-H');
    view.content.forEach(checkbox => { checkbox.checked = checkbox.value === 'component_summary'; });
    view.context.setCmfPulseFeature('general');
    view.context.setCmfPulseFeature('ppt');
    assert.deepEqual(Array.from(view.context.getCmfPulseSelectedContent()), ['component_summary']);
    assert.deepEqual(view.requests[0].payload.contentSections, ['open_cmf_issues', 'pending_cmf_review']);
    view.complete(0, { Success: true, Answer: 'Report ready', HasPptx: true, PptxUrl: 'fixture.pptx', SlideCount: 17 });
    await work;
    assert.ok(!view.messages.some(message => message.pptxUrl));
    assert.equal(view.messages.at(-1).removed, true);
    assert.equal(view.context.getCmfPulseFeatureState('ppt').busy, false);
});

test('Pulse PPT returning to an earlier selection cannot resurrect an in-flight report', async () => {
    const view = createPulseConversation();
    view.context.setCmfPulseFeature('ppt');
    const work = view.context.sendCmfPulsePrompt();
    view.content[0].checked = false;
    view.context.updateCmfPulseContentSelection();
    view.content[0].checked = true;
    view.context.updateCmfPulseContentSelection();
    view.complete(0, { Success: true, HasPptx: true, PptxUrl: 'stale.pptx' });
    await work;
    assert.ok(!view.messages.some(message => message.pptxUrl));
    assert.equal(view.context.getCmfPulseFeatureState('ppt').busy, false);
});

test('Pulse PPT content choices generate from checked platforms regardless of hidden report text', async () => {
    for (const text of ['', '   ']) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature('ppt');
        view.element('cmfPulseInput').value = text;
        const selected = view.content.filter(checkbox => checkbox.checked).map(checkbox => checkbox.value);
        const work = view.context.sendCmfPulsePrompt();
        assert.equal(view.requests.length, 1);
        assert.deepEqual(view.requests[0].payload.contentSections, selected);
        assert.deepEqual(view.requests[0].payload.selectedPlatforms, ['NVL-H']);
        assert.equal('platform' in view.requests[0].payload, false);
        assert.equal('prompt' in view.requests[0].payload, false);
        assert.equal(view.element('cmfPulseSubmitBtn').disabled, true);
        assert.equal(view.element('cmfPulseSubmitBtn').textContent, 'Working...');
        assert.equal(view.messages.at(-1).text, 'Generating your PowerPoint report...');
        await view.context.sendCmfPulsePrompt();
        assert.equal(view.requests.length, 1);
        view.complete(0, { Success: true, Answer: 'Report ready', HasPptx: true, PptxUrl: 'fixture.pptx', SlideCount: selected.length + 1 });
        await work;
        assert.equal(view.messages.at(-1).slideCount, selected.length + 1);
        assert.equal(view.element('cmfPulseSubmitBtn').disabled, false);
        assert.equal(view.element('cmfPulseSubmitBtn').textContent, 'Generate');
    }
});

test('Pulse feature tabs still require report text for General Query and Trend Graph', async () => {
    for (const feature of ['general', 'trend']) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature(feature);
        await view.context.sendCmfPulsePrompt();
        assert.equal(view.requests.length, 0);
        assert.equal(view.messages.length, 0);
    }
});

test('Pulse PPT content choices reject an empty selection even when report text is blank', async () => {
    const view = createPulseConversation();
    view.context.setCmfPulseFeature('ppt');
    view.content.forEach(checkbox => { checkbox.checked = false; });
    await view.context.sendCmfPulsePrompt();
    assert.equal(view.requests.length, 0);
    assert.equal(view.element('cmfPulseContentError').hidden, false);
    assert.match(view.element('cmfPulseContentError').textContent, /Select at least one/);
    assert.equal(view.element('cmfPulseContentError').focused, true);
});

test('Pulse PPT content choices reject an empty selection without clearing the draft or sending a request', async () => {
    const view = createPulseConversation();
    view.context.setCmfPulseFeature('ppt');
    view.content.forEach(checkbox => { checkbox.checked = false; });
    view.element('cmfPulseInput').value = 'Keep this report draft';
    await view.context.sendCmfPulsePrompt();
    assert.equal(view.requests.length, 0);
    assert.equal(view.messages.length, 0);
    assert.equal(view.element('cmfPulseInput').value, 'Keep this report draft');
    assert.equal(view.element('cmfPulseContentError').hidden, false);
    assert.match(view.element('cmfPulseContentError').textContent, /Select at least one/);
    assert.equal(view.element('cmfPulseContentError').focused, true);
    view.content[0].checked = true;
    view.context.updateCmfPulseContentSelection();
    assert.equal(view.element('cmfPulseContentError').hidden, true);
    assert.equal(view.context.getCmfPulseSelectedContent().length, 1);
});

test('Pulse feature tabs route concurrent out-of-order replies back to their own conversations', async () => {
    const view = createPulseConversation();
    view.context.setCmfPulseFeature('ppt');
    const pptWork = view.context.sendCmfPulsePrompt('PPT request');
    await view.context.sendCmfPulsePrompt('Duplicate click');
    assert.equal(view.requests.length, 1);
    view.context.setCmfPulseFeature('general');
    const generalWork = view.context.sendCmfPulsePrompt('General request');
    view.complete(1, { Success: true, Answer: 'General answer' });
    await generalWork;
    view.complete(0, { Success: true, Answer: 'PPT answer', HasPptx: true, PptxUrl: 'report.pptx' });
    await pptWork;
    assert.equal(view.context.window._cmfPulseFeature, 'general');
    assert.equal(view.element('cmfPulseSubmitBtn').textContent, 'Send');
    assert.equal(view.messages.find(message => message.pptxUrl === 'report.pptx').feature, 'ppt');
    assert.equal(view.messages.find(message => message.text === 'General answer').feature, 'general');
    const nextWork = view.context.sendCmfPulsePrompt('Follow up');
    assert.deepEqual(view.requests[2].payload.history.map(message => message.Text), ['General request', 'General answer']);
    view.complete(2, { Success: true, Answer: 'Follow-up answer' });
    await nextWork;
});

test('General Query failures keep the server reference, restore the draft and do not enter conversation history', async () => {
    const view = createPulseConversation();
    const work = view.context.sendCmfPulsePrompt('Count open CMFs');
    view.complete(0, { Success: false, Message: 'Provider HTTP 503. Reference: sample-reference.' });
    await work;
    assert.match(view.messages.at(-1).text, /503.*sample-reference/);
    assert.equal(view.context.getCmfPulseFeatureState('general').history.length, 0);
    assert.equal(view.context.getCmfPulseFeatureState('general').draft, 'Count open CMFs');
    assert.equal(view.element('cmfPulseInput').value, 'Count open CMFs');
    assert.equal(view.element('cmfPulseSubmitBtn').disabled, false);
});

test('Pulse feature tabs keep failed requests in their original view and restore its send action', async () => {
    const view = createPulseConversation();
    view.context.setCmfPulseFeature('trend');
    const work = view.context.sendCmfPulsePrompt('Trend request');
    view.context.setCmfPulseFeature('general');
    view.pending[0].reject(new Error('Network failed'));
    await work;
    assert.match(view.messages.at(-1).text, /Error communicating/);
    assert.equal(view.messages.at(-1).feature, 'trend');
    assert.equal(view.context.getCmfPulseFeatureState('trend').history.length, 0);
    view.context.setCmfPulseFeature('trend');
    assert.equal(view.element('cmfPulseSubmitBtn').disabled, false);
    assert.equal(view.element('cmfPulseSubmitBtn').textContent, 'Generate Graph');
});

function createPulseTemplateUpload() {
    const elements = new Map();
    const requests = [];
    const pending = [];
    const context = vm.createContext({ window: {}, document: { getElementById(id) {
        if (!elements.has(id)) elements.set(id, { hidden: id === 'cmfPulseTemplateEditor', value: '', textContent: '', disabled: false, attributes: {},
            setAttribute(name, value) { this.attributes[name] = value; }, focus() { this.focused = true; } });
        return elements.get(id);
    } }, fetch(url, options) {
        requests.push({ endpoint: url.split('/').pop(), payload: JSON.parse(options.body), credentials: options.credentials });
        return new Promise((resolve, reject) => pending.push({ resolve, reject }));
    } });
    const start = source.indexOf('        function toggleCmfPulseTemplatePanel()');
    const end = source.indexOf('        function renderCmfPulseInlineChart', start);
    assert.ok(start > 0 && end > start);
    vm.runInContext(source.slice(start, end), context);
    async function complete(result, failure = false) {
        const request = pending.shift();
        assert.ok(request);
        if (failure) request.reject(new Error('Network failed'));
        else request.resolve({ ok: true, json: async () => ({ d: result }) });
        await new Promise(resolve => setImmediate(resolve));
    }
    async function open() {
        const work = context.toggleCmfPulseTemplatePanel();
        await complete({ Success: true, UploadToken: 'session-upload-token', ActiveTemplate: 'template.pptx' });
        await work;
    }
    return { context, elements, requests, pending, complete, open };
}

test('Pulse PPT template upload opens the two-slide guide and verifies access before enabling upload', async () => {
    const upload = createPulseTemplateUpload();
    const open = upload.context.toggleCmfPulseTemplatePanel();
    assert.equal(upload.elements.get('cmfPulseTemplateEditor').hidden, false);
    assert.equal(upload.elements.get('cmfPulseTemplateUploadButton').disabled, true);
    assert.equal(upload.elements.get('cmfPulseTemplateGuideTitle').focused, true);
    assert.equal(upload.requests[0].endpoint, 'GetPulsePptxTemplateUploadInfo');
    await upload.complete({ Success: true, UploadToken: 'token', ActiveTemplate: 'template.pptx' });
    await open;
    assert.equal(upload.elements.get('cmfPulseTemplateUploadButton').disabled, false);
    assert.equal(upload.elements.get('cmfPulseTemplateUploadToggle').attributes['aria-expanded'], 'true');
    assert.match(source, /\.cmf-pulse-drawer\s*\{[^}]*max-width:\s*calc\(100vw - 28px\)/);
    const guideStart = source.indexOf('<section id="cmfPulseTemplateEditor"');
    const markup = source.slice(guideStart, source.indexOf('</section>', guideStart));
    assert.match(markup, /Exactly 2 slides/);
    assert.match(markup, /Cover:<\/strong> must be blank except for an optional footer/);
    assert.match(markup, /Content page:<\/strong> must be blank except for an optional footer/);
    assert.match(markup, /Do not add Title or Subtitle placeholders or text boxes/);
    assert.match(markup, /Do not add Title or Body\/Content placeholders/);
    assert.match(markup, /footer text and formatting are carried forward unchanged/);
    assert.match(markup, /If absent, no footer is added/);
    assert.match(markup, /Only optional footer text may be supplied/);
    assert.doesNotMatch(markup, /receives the report scope|separate Title and Subtitle placeholders|Missing required fields|placeholders or text boxes are optional|Content placeholders are optional/);
    assert.ok(markup.indexOf('cmfPulseTemplateUploadRules') < markup.indexOf('id="cmfPulseTemplatePath"'));
    assert.ok(markup.indexOf('id="cmfPulseTemplatePath"') < markup.indexOf('id="cmfPulseTemplateUploadButton"'));
});

test('Pulse PPT template upload reports missing paths and wrong extensions without sending an upload', async () => {
    const upload = createPulseTemplateUpload();
    await upload.open();
    for (const value of ['', 'C:\\Templates\\blueprint.txt']) {
        upload.context.document.getElementById('cmfPulseTemplatePath').value = value;
        await upload.context.uploadCmfPulsePptxTemplate();
        assert.match(upload.elements.get('cmfPulseTemplateUploadStatus').textContent, /Upload failed.*not changed/);
        assert.match(upload.elements.get('cmfPulseTemplateUploadStatus').className, /is-error/);
    }
    assert.equal(upload.requests.length, 1);
});

test('Pulse PPT template upload keeps validation failures visible and renders server details as text', async () => {
    const upload = createPulseTemplateUpload();
    await upload.open();
    upload.context.document.getElementById('cmfPulseTemplatePath').value = 'C:\\Templates\\three-slides.pptx';
    const work = upload.context.uploadCmfPulsePptxTemplate();
    assert.equal(upload.elements.get('cmfPulseTemplateUploadButton').disabled, true);
    assert.equal(upload.requests[1].payload.uploadToken, 'session-upload-token');
    assert.equal(upload.requests[1].credentials, 'same-origin');
    await upload.complete({ Success: false, Message: 'Upload failed. Active template not changed.', Errors: ['Exactly 2 slides are required.', '<img src=x onerror=alert(1)>'] });
    await work;
    const status = upload.elements.get('cmfPulseTemplateUploadStatus');
    assert.match(status.textContent, /Exactly 2 slides/);
    assert.ok(status.textContent.includes('<img src=x onerror=alert(1)>'));
    assert.equal(status.innerHTML, undefined);
    assert.match(status.className, /is-error/);
    assert.equal(upload.elements.get('cmfPulseTemplateEditor').hidden, false);
    assert.equal(upload.elements.get('cmfPulseTemplateUploadButton').disabled, false);
});

test('Pulse PPT template upload prevents duplicate submissions and confirms successful activation', async () => {
    const upload = createPulseTemplateUpload();
    await upload.open();
    upload.context.document.getElementById('cmfPulseTemplatePath').value = 'C:\\Templates\\two-slides.pptx';
    const work = upload.context.uploadCmfPulsePptxTemplate();
    await upload.context.uploadCmfPulsePptxTemplate();
    assert.equal(upload.requests.length, 2);
    await upload.complete({ Success: true, Message: 'Template uploaded successfully.', Errors: [], FileName: 'template.pptx' });
    await work;
    assert.match(upload.elements.get('cmfPulseTemplateUploadStatus').className, /is-success/);
    assert.match(upload.elements.get('cmfPulseTemplateActiveFile').textContent, /template.pptx.*Updated just now/);
    assert.equal(upload.elements.get('cmfPulseTemplatePath').disabled, false);
    assert.equal(upload.elements.get('cmfPulseTemplateUploadButton').attributes['aria-busy'], 'false');
});

test('Pulse PPT template upload reports an uncertain network outcome without claiming the active file is unchanged', async () => {
    const upload = createPulseTemplateUpload();
    await upload.open();
    upload.context.document.getElementById('cmfPulseTemplatePath').value = 'C:\\Templates\\two-slides.pptx';
    const work = upload.context.uploadCmfPulsePptxTemplate();
    await upload.complete(null, true);
    await work;
    assert.match(upload.elements.get('cmfPulseTemplateUploadStatus').textContent, /could not be confirmed/);
    assert.doesNotMatch(upload.elements.get('cmfPulseTemplateUploadStatus').textContent, /not changed/);
    assert.equal(upload.elements.get('cmfPulseTemplateUploadButton').disabled, false);
});

function createCmfAnalysis() {
    const elements = new Map();
    const requests = [];
    const pending = [];
    const tags = [];
    const context = vm.createContext({
        window: {}, console,
        document: { getElementById(id) {
            if (!elements.has(id)) elements.set(id, {
                textContent: '', innerHTML: '', style: {},
                classList: { add() {}, remove() {} }, setAttribute() {}, removeAttribute() {}
            });
            return elements.get(id);
        } },
        stopCmfSightingChat() {}, closeAiSummaryDrawer() {}, setCmfDrawerMode() {},
        resetCmfSightingChat() {}, updateCmfAssistantPromotedId() {}, updatePendingRecommendationBadge() {},
        getIssuePendingPlatformValue: () => 'CMF_EVAL_ALL_COMPONENTS_TABLE',
        getPlatformDisplayLabel: value => value,
        updateCmfAssistantTag: tag => tags.push(tag),
        fetch: (url, options) => {
            requests.push({ endpoint: url.split('/').pop(), payload: JSON.parse(options.body) });
            return new Promise((resolve, reject) => pending.push({ resolve, reject }));
        }
    });
    for (const name of ['renderIssueDescriptionSkeleton', 'renderImpactSummarySkeleton', 'renderCmfRecommendationSkeleton',
        'renderSightingQualityAssessmentSkeleton', 'renderSightingQualityAssessmentUnavailable',
        'renderSightingQualityAssessment', 'renderIssueDescriptionText', 'renderImpactSummaryText']) {
        context[name] = value => name + ':' + (typeof value === 'string' ? value : '');
    }
    context.renderCmfAssistantRecommendation = result => result.Recommendation + ':' + result.Evidence;
    context.renderMergedCmfRecommendation = result => result.Evidence;
    const definition = source.match(/        async function openCmfPendingRecommendationModal\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    vm.runInContext(definition[0], context);
    const run = context.openCmfPendingRecommendationModal('123', 'Display issue', 'graphics', '', 'cmf_ask');
    async function complete(result = { Success: true, Summary: 'Test summary' }, reject = false) {
        const request = pending.shift();
        assert.ok(request, 'a request must be pending');
        if (reject) request.reject(new Error('Service unavailable'));
        else request.resolve({ json: async () => ({ d: result }) });
        await new Promise(resolve => setImmediate(resolve));
    }
    return { context, elements, requests, pending, tags, run, complete };
}

const cmfAnalysisOrder = ['GetSightingDescription', 'GetSightingFixStatus', 'GetSightingImpactSummary',
    'GetSightingQualityAssessment', 'GetCmfPendingRecommendation'];

test('CMF Analysis awaits each endpoint in order and preserves the existing recommendation path', async () => {
    const drawer = createCmfAnalysis();
    assert.equal(drawer.elements.get('cmfRecCpId').textContent, '123');
    assert.equal(drawer.elements.get('cmfRecTitle').textContent, 'Display issue');
    for (let index = 0; index < cmfAnalysisOrder.length; index++) {
        assert.deepEqual(drawer.requests.map(request => request.endpoint), cmfAnalysisOrder.slice(0, index + 1));
        assert.equal(drawer.pending.length, 1, 'no endpoints may overlap');
        await drawer.complete(index === 4 ? { Success: true, Recommendation: 'CMF_REVIEW', Evidence: 'Existing scoring' }
            : { Success: true, Summary: 'Test summary', CompletenessRecommendation: null });
    }
    await drawer.run;
    assert.deepEqual(drawer.tags, ['CMF_REVIEW']);
    assert.match(drawer.elements.get('cmfAssistantRecommendationBody').innerHTML, /Existing scoring/);
});

test('CMF Analysis carries out recommendation scoring and tags CMF_INCOMPLETE when SQA has missing fields', async () => {
    const drawer = createCmfAnalysis();
    for (let index = 0; index < 4; index++) await drawer.complete();
    assert.deepEqual(drawer.requests.map(request => request.endpoint), cmfAnalysisOrder);
    await drawer.complete({
        Success: true,
        Recommendation: 'CMF_INCOMPLETE',
        OverallQualityScore: 81,
        RuleScores: [
            { RuleId: 'S', RuleName: 'Severity', Score: '3', Evaluation: 'Driver hang' },
            { RuleId: 'O', RuleName: 'Occurrence', Score: '2', Evaluation: 'Sporadic' }
        ],
        Evidence: '- **Key risk drivers:** Severity S3\n- **Why the score is 3.25/4:** Individual metrics evaluate to 3.25/4\n- **AI Recommendation:** Steps to Reproduce are missing from the sighting, so **CMF_INCOMPLETE** is recommended.'
    });
    await drawer.run;
    assert.deepEqual(drawer.tags, ['CMF_INCOMPLETE']);
    assert.match(drawer.elements.get('cmfAssistantRecommendationBody').innerHTML, /CMF_INCOMPLETE/);
    assert.match(drawer.elements.get('cmfAssistantRecommendationBody').innerHTML, /Steps to Reproduce are missing/);
    assert.equal(drawer.pending.length, 0);
});

for (const transportFailure of [false, true]) {
    test('CMF Analysis does not recommend after SQA ' + (transportFailure ? 'transport failure' : 'service failure'), async () => {
        const drawer = createCmfAnalysis();
        for (let index = 0; index < 3; index++) await drawer.complete();
        await drawer.complete({ Success: false }, transportFailure);
        await drawer.run;
        assert.equal(drawer.requests.length, 4);
        assert.deepEqual(drawer.tags, ['Unavailable']);
        assert.match(drawer.elements.get('cmfAssistantRecommendationBody').innerHTML, /could not be completed/);
    });
}

test('CMF Analysis still assesses HSD quality when an earlier narrative request fails', async () => {
    const drawer = createCmfAnalysis();
    await drawer.complete(null, true);
    await drawer.complete();
    await drawer.complete();
    await drawer.complete({ Success: false });
    await drawer.run;
    assert.deepEqual(drawer.requests.map(request => request.endpoint), cmfAnalysisOrder.slice(0, 4));
    assert.match(drawer.elements.get('cmfAssistantSightingDescription').innerHTML, /Description unavailable/);
});

test('CMF Analysis ignores stale results and stops after the drawer is closed or replaced', async () => {
    const drawer = createCmfAnalysis();
    const description = drawer.elements.get('cmfAssistantSightingDescription').innerHTML;
    drawer.context.window._cmfSightingChatPayload = null;
    await drawer.complete();
    await drawer.run;
    assert.equal(drawer.requests.length, 1);
    assert.equal(drawer.elements.get('cmfAssistantSightingDescription').innerHTML, description);
    assert.deepEqual(drawer.tags, []);
});

test('CMF Analysis recommendation displays overall score, metric chips, and incomplete reasoning with missing fields', () => {
    const context = vm.createContext({
        escapeHtml: value => value,
        normalizeCmfRecommendationLabel: value => value,
        normalizeCmfDimensionScores: rules => rules,
        calculateDisplayedCmfScore: () => 3.25,
        normalizeWeightedCmfScore: () => 3.25,
        formatWeightedCmfScore: () => '3.25',
        buildCmfAssistantRecommendationReasoning: (rec, score, rules, evidence) => [evidence],
        renderCmfMetricChips: () => '<div class="metric-chips">Chips</div>',
        renderCmfReasoningBullets: items => items.join('|'),
        renderCmfRecommendationFeedbackBar: () => ''
    });
    const definition = source.match(/        function renderCmfAssistantRecommendation\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    vm.runInContext(definition[0], context);
    const html = context.renderCmfAssistantRecommendation({
        Recommendation: 'CMF_INCOMPLETE',
        OverallQualityScore: 81,
        RuleScores: [{ RuleId: 'S', Score: '3' }],
        Evidence: 'Steps to Reproduce are missing from the sighting, so **CMF_INCOMPLETE** is recommended.'
    });
    assert.match(html, /3\.25\/4/);
    assert.match(html, /metric-chips/);
    assert.match(html, /Steps to Reproduce are missing from the sighting/);
});

function createDrawer(response) {
    const ids = [
        'cmfRecTitleRow', 'cmfRecSightingRow', 'cmfAssistantSightingDetails',
        'cmfAssistantFixStatusSection', 'cmfAssistantFixStatus',
        'cmfAssistantQualityAssessment', 'cmfAssistantRecommendationSection',
        'cmfAssistantImpactSection', 'cmfRecQuality', 'cmfRecReasoningSection',
        'cmfRecActions', 'cmfDecisionDetailsBody', 'cmfRecHeading', 'cmfRecDrawerBg',
        'cmfRecDrawer', 'cmfRecRecommendation', 'cmfRecEvidence', 'cmfRecCpId',
        'cmfRecTitle', 'cmfRecComponent', 'cmfSightingChatPanel', 'btnCmfDrawerRefresh'
    ];
    const elements = new Map(ids.map(id => {
        const classes = new Set(id === 'cmfDecisionDetailsBody' ? ['cmf-rec-hidden'] : []);
        return [id, {
            textContent: '',
            innerHTML: '',
            style: {},
            classList: {
                add: value => classes.add(value),
                remove: value => classes.delete(value),
                contains: value => classes.has(value),
                toggle(value, hidden) {
                    if (hidden) classes.add(value);
                    else classes.delete(value);
                }

            }
        }];
    }));
    elements.get('cmfRecReasoningSection').style.display = 'none';
    const requests = [];
    const context = vm.createContext({
        document: { getElementById: id => elements.get(id) },
        console,
        getIssuePendingPlatformValue: () => 'CMF_OVERALL_ALL_COMPONENTS_TABLE',
        buildCmfPendingRowsContext: () => 'Filtered visible sightings',
        renderCmfBriefList: items => items.join('|'),
        renderCmfRecommendationHighlights: text => text,
        fetch: async (url, options) => {
            requests.push({ url, body: JSON.parse(options.body) });
            return { json: async () => ({ d: response }) };
        }
    });
    for (const name of ['setCmfDrawerMode', 'openCmfPendingInsights', 'openCmfPendingImpactModal']) {
        const definition = source.match(new RegExp(
            '        function ' + name + '\\([^)]*\\) \\{[\\s\\S]*?\\r?\\n        \\}'
        ));
        assert.ok(definition, name + ' must remain defined in the portal');
        vm.runInContext(definition[0], context);
    }
    return { context, elements, requests };
}

test('CMF Analysis exposes low-confidence guideline explanations only on borderline metrics', () => {
    const context = vm.createContext({
        escapeHtml: value => String(value).replace(/</g, '&lt;').replace(/>/g, '&gt;'),
        normalizeDimensionScore: value => value,
        extractBriefCmfContributingFactor: rule => rule.Evaluation,
        buildDistinctClientMetricFactor: () => 'Distinct factor',
        getCmfMetricScoreClass: () => 'score',
        buildCmfMetricDisplayName: rule => rule.RuleName
    });
    const definition = source.match(/        function renderCmfMetricChips\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    vm.runInContext(definition[0], context);
    const rules = [
        { RuleId: 'S', RuleName: 'Severity', Score: '3', Evaluation: 'Display loss',
            MatchConfidence: 'Borderline', BorderlineNote: 'No guideline for <display loss>' },
        { RuleId: 'B', RuleName: 'Business Impact', Score: '3', Evaluation: 'Validation blocked',
            MatchConfidence: 'Direct' }
    ];
    const html = context.renderCmfMetricChips(rules);
    assert.equal((html.match(/Low Confidence/g) || []).length, 1);
    assert.match(html, /role="tooltip">No guideline for &lt;display loss&gt;/);
    rules[0].MatchConfidence = 'Direct';
    assert.doesNotMatch(context.renderCmfMetricChips(rules), /Low Confidence/);
});

test('SQA details and Back preserve the existing AI Recommendation and follow-up panel', () => {
    const { context, elements } = createDrawer({});
    const assessment = { score: 86, fields: [{ name: 'SoC Stepping', status: 'Missing' }] };
    context.window = { CMF_PORTAL: { currentSightingQualityAssessment: { assessment, payload: { cpId: '123' } } } };
    context.renderSightingQualityDetails = value => value.fields[0].name + ': ' + value.fields[0].status;
    for (const name of ['showSightingQualityDetails', 'returnToCmfAssistantFromQualityDetails']) {
        const definition = source.match(new RegExp('        function ' + name + '\\([^)]*\\) \\{[\\s\\S]*?\\r?\\n        \\}'));
        assert.ok(definition, name + ' must remain available');
        vm.runInContext(definition[0], context);
    }
    elements.get('cmfAssistantRecommendationSection').innerHTML = 'AI Recommendation: Committee review';
    context.showSightingQualityDetails();
    assert.equal(elements.get('cmfDecisionDetailsBody').classList.contains('cmf-rec-hidden'), false);
    assert.equal(elements.get('cmfDecisionDetailsBody').innerHTML, 'SoC Stepping: Missing');
    assert.equal(elements.get('cmfAssistantRecommendationSection').classList.contains('cmf-rec-hidden'), true);
    assert.equal(elements.get('cmfSightingChatPanel').classList.contains('cmf-rec-hidden'), true);
    context.returnToCmfAssistantFromQualityDetails();
    assert.equal(elements.get('cmfDecisionDetailsBody').classList.contains('cmf-rec-hidden'), true);
    assert.equal(elements.get('cmfAssistantRecommendationSection').classList.contains('cmf-rec-hidden'), false);
    assert.equal(elements.get('cmfAssistantRecommendationSection').innerHTML, 'AI Recommendation: Committee review');
    assert.equal(elements.get('cmfSightingChatPanel').classList.contains('cmf-rec-hidden'), false);
    assert.equal(elements.get('btnCmfDrawerRefresh').style.display, 'inline-flex');
});

test('the integrated inline JavaScript is syntactically valid', () => {
    const script = source.match(/<script type="text\/javascript">([\s\S]*?)<\/script>/);
    assert.ok(script);
    new vm.Script(script[1].replace(/<%[\s\S]*?%>/g, '0'));
});

test('pending summary normalizes missing iDST placeholders before counting and building issue links', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const expressions = Array.from(server.matchAll(/CASE\s+WHEN idst_mapping\.idst_display_name IS NULL[\s\S]*?END AS idst_name/g), match => match[0]);
    assert.equal(expressions.length, 2);
    assert.equal(expressions[0], expressions[1]);
    assert.match(expressions[0], /LOWER\(LTRIM\(RTRIM\(idst_mapping\.idst_display_name\)\)\) = 'no idst assigned' THEN 'Unassigned'/);
    assert.match(expressions[0], /ELSE LTRIM\(RTRIM\(idst_mapping\.idst_display_name\)\)/);
    assert.match(server, /GROUP BY component_group, idst_name/);
});

test('dashboard pending counts and issue links use only the pending ingredient platform-qualified iDST mapping', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const joins = Array.from(server.matchAll(/LEFT JOIN \(" \+ pendingIdstMappingSql \+ @"\) AS idst_mapping[\s\S]*?WHERE pending.status NOT IN \('complete', 'rejected'\)/g), match => match[0]);
    assert.equal(joins.length, 2);
    assert.equal(joins[0], joins[1]);
    assert.match(joins[0], /idst_mapping.component = pending.component_group/);
    assert.match(joins[0], /idst_mapping.source_platform = pending.source_platform/);
    const queries = Array.from(server.matchAll(/using \(SqlCommand (?:pendingIdsCommand|pendingCommand) = CmfPlatformCatalog.CreateReadCommand\(@"([\s\S]*?)", con\)\)/g), match => match[1]);
    assert.equal(queries.length, 2);
    for (const query of queries) assert.doesNotMatch(query, /src_comp|componentLookupSourceSql/);
    assert.match(server, /BuildPendingIdstMappingSql\(isOverall\s*\? \(IEnumerable<string>\)GetOverallAggregateSourceTables\(\) : new\[\] \{ platformTable \}\)/);
    assert.match(server, /string pendingIdstMappingSql = BuildPendingIdstMappingSql\(pendingPlatforms\)/);
    const helper = server.match(/    private static string BuildPendingIdstMappingSql\([^)]*\)[\s\S]*?\r?\n    \}/);
    assert.ok(helper);
    for (const suffix of ['NVL', 'PTL', 'WCL']) assert.ok(helper[0].includes('idst_mapping_table_' + suffix));
    assert.match(helper[0], /: "idst_mapping_table"/);
});

test('weekly Closed bars keep unique and duplicate counts separate and use closure dates for complete and rejected records', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const closed = server.match(/resolved_issues AS \(([\s\S]*?)\r?\n\),\r?\nimplemented_issues AS/);
    assert.ok(closed);
    assert.match(closed[1], /BuildWeeklyClosedPredicate\("src", "w.week_offset"\)/);
    assert.doesNotMatch(closed[1], /implemented_date/);
    assert.match(closed[1], /JOIN " \+ weeklyFlowSourceSql \+ @"/);
    assert.match(server, /string weeklyFlowSourceSql = "\(" \+ BuildSummaryIssueComponentSourceSql\(dashboardPlatform\)/);
    assert.match(server, /string weeklyUniquePredicate = BuildSummaryIssueRecordTypePredicate\("src", true, false\)/);
    assert.match(server, /string weeklyDuplicatePredicate = BuildSummaryIssueRecordTypePredicate\("src", false, true\)/);
    assert.match(server, /string weeklyFlowPredicate = BuildSummaryIssueRecordTypePredicate\("src", true, true\)/);
    assert.match(closed[1], /COUNT\(CASE WHEN " \+ weeklyUniquePredicate \+ @" THEN 1 END\) AS count_value/);
    assert.match(closed[1], /COUNT\(CASE WHEN " \+ weeklyDuplicatePredicate \+ @" THEN 1 END\) AS duplicate_count_value/);
    const implemented = server.match(/implemented_issues AS \(([\s\S]*?)\r?\n\)\r?\nSELECT/);
    assert.ok(implemented);
    assert.match(implemented[1], /TRY_CAST\(implemented_date AS DATE\)/);
    assert.doesNotMatch(implemented[1], /closed_date/);
    const drilldown = server.match(/    public static SummaryIssueLinksResponse GetTrendWeekIssueLinks\([^)]*\)[\s\S]*?\r?\n    \}/);
    assert.ok(drilldown);
    assert.match(drilldown[0], /BuildWeeklyClosedPredicate\("src", "@week_offset"\)/);
    assert.match(drilldown[0], /bool includeDuplicates = false/);
    assert.doesNotMatch(drilldown[0], /TRY_CAST\(src\.implemented_date AS DATE\)|<> 'rejected'/);
    assert.match(drilldown[0], /BuildTrendWeekEndStatusPredicate\("src", cutoffSql, false, "@week_offset"\)/);
    assert.match(drilldown[0], /BuildTrendWeekEndStatusPredicate\("src", cutoffSql, true, "@week_offset"\)/);
});

test('weekly Accepted bars and details use acceptance-week intake regardless of resolution', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const open = server.match(/new_issues AS \(([\s\S]*?)\r?\n\),\r?\nresolved_issues AS/);
    assert.ok(open);
    assert.match(open[1], /CmfSummaryTrendService\.BuildWeeklyOpenPredicate\("src", "w.week_offset"\)/);
    assert.doesNotMatch(open[1], /status.*= 'open'/);
    assert.match(server, /CmfSummaryTrendService\.BuildWeeklyOpenPredicate\("src", "@week_offset"\)/);
    assert.match(server, /weekPredicate = allowOpen && allowClosed \? "\(\(" \+ openPredicate/);
    assert.match(server, /: allowOpen \? openPredicate : closedPredicate/);
    const service = fs.readFileSync(path.join(__dirname, '..', '..', 'App_Code', 'CmfSummaryTrendService.cs'), 'utf8');
    const predicate = service.match(/    public static string BuildWeeklyOpenPredicate\([^)]*\)[\s\S]*?\r?\n    \}/);
    assert.ok(predicate);
    assert.match(predicate[0], /date_cmf_decided/);
    assert.doesNotMatch(predicate[0], /date_cmf_ask|implemented_date|closed_date|status|cutoff/);
});

test('week-end backlog status buckets and acceptance timing align with summary cards and drilldowns', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const predicate = server.match(/    private static string BuildTrendWeekEndStatusPredicate\([^)]*\)[\s\S]*?\r?\n    \}/);
    assert.ok(predicate);
    assert.match(predicate[0], /string openStatusPredicate = prefix \+ "status = 'open'"/);
    assert.match(predicate[0], /implemented \? prefix \+ "status IN \('implemented', 'verified', 'future'\)" : openStatusPredicate/);
    assert.equal((predicate[0].match(/status IN \('implemented', 'verified', 'future', 'complete', 'rejected'\)/g) || []).length, 2);
    assert.match(predicate[0], /string historicalPredicate = "TRY_CAST\(" \+ prefix \+ "date_cmf_decided AS DATE\)/);
    assert.doesNotMatch(predicate[0], /date_cmf_ask|status NOT IN/);
    assert.match(server, /BuildTrendWeekEndStatusPredicate\("src", cutoffSql, false, "@week_offset"\)/);
    assert.match(server, /BuildTrendWeekEndStatusPredicate\("src", cutoffSql, true, "@week_offset"\)/);
});

test('trend snapshots expose separate duplicate flow and week-end counts without changing unique balances', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    assert.match(server, /string weekEndSourceSql[\s\S]*?WHERE cmf_request = 'cmf_ok'/);
    assert.match(server, /string weekEndDuplicateSourceSql[\s\S]*?WHERE cmf_request = 'cmf_duplicate'/);
    for (const [field, ordinal] of [['NewDuplicateIssues', 7], ['ResolvedDuplicateIssues', 8],
        ['WeekEndOpenDuplicateIssues', 9], ['WeekEndImplementedDuplicateIssues', 10]]) {
        assert.match(server, new RegExp('public int ' + field + ' \\{ get; set; \\}'));
        assert.match(server, new RegExp('point\\.' + field + ' = reader\\.IsDBNull\\(' + ordinal + '\\) \\? 0 : reader\\.GetInt32\\(' + ordinal + '\\)'));
    }
    assert.match(server, /weekEndDuplicateSourceSql \+ @" WHERE " \+ BuildTrendWeekEndStatusPredicate\("platform_cmf_issues", weekEndCutoffSql, false, "w.week_offset"\)/);
    assert.match(server, /weekEndDuplicateSourceSql \+ @" WHERE " \+ BuildTrendWeekEndStatusPredicate\("platform_cmf_issues", weekEndCutoffSql, true, "w.week_offset"\)/);
});

test('one shared Updated timestamp follows Mode outside tab-specific panels', () => {
    const header = source.match(/<header class="portal-app-header">([\s\S]*?)<\/header>/);
    assert.ok(header);
    assert.match(header[1], /<div class="header-user-mode">[\s\S]*?ID="ddlUserMode"[\s\S]*?<\/asp:DropDownList>\s*<div class="portal-header-updated">Updated <asp:Label ID="lblHomeDashboardGeneratedAt"/);
    assert.ok(header[1].indexOf('lblHomeDashboardGeneratedAt') < header[1].indexOf('ID="dashboardHeaderTools"'));
    assert.equal((source.match(/ID="lblHomeDashboardGeneratedAt"/g) || []).length, 1);
    assert.doesNotMatch(source, /lblCmfSummaryGeneratedAt|dashboard-platform-updated/);
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    assert.match(server, /lblHomeDashboardGeneratedAt.Text = snapshot.GeneratedAt;/);
    assert.doesNotMatch(server, /lblCmfSummaryGeneratedAt|lblHomeDashboardGeneratedAt.Visible\s*=\s*false/);
    const theme = fs.readFileSync(path.join(__dirname, '..', '..', 'Content', 'cmf-portal-theme.css'), 'utf8');
    assert.match(theme, /body \.portal-app-header \.portal-header-updated \{[^}]*white-space: nowrap;/);
});

test('accepted date filtering is fixed for saved sessions and range changes without a basis dropdown', () => {
    assert.match(source, /<asp:DropDownList ID="ddlDashboardDateMode"/);
    assert.match(source, /<% if \(ddlDashboardDateMode.SelectedValue != "all"\) \{ %>\s*<span class="dashboard-date-basis-label">CMFs Accepted<%= ddlDashboardDateMode.SelectedValue == "today" \? string.Empty : " in" %><\/span>\s*<% \} %>\s*<asp:DropDownList ID="ddlDashboardDateMode"/);
    assert.doesNotMatch(source, /ddlDashboardDateBasis/);
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    assert.doesNotMatch(server, /ddlDashboardDateBasis/);
    assert.match(server, /CmfDashboardDateFilter\.TryCreate\(saved == null \? "all" : saved\.Mode,\s*"cmf-accepted",/);
    assert.match(server, /CmfDashboardDateFilter\.TryCreate\(ddlDashboardDateMode\.SelectedValue,\s*"cmf-accepted",/);
    assert.match(server, /BuildPendingPredicate\("pending_dates"\)/);
    assert.match(server, /BuildPendingPredicate\("pending_bucket_src"\)/);
    assert.doesNotMatch(server, /BuildPredicate\("pending_/);
    assert.doesNotMatch(server, /FROM " \+ pendingTable \+ " WHERE " \+ GetDashboardDateFilter\(\)\.BuildPredicate/);
});

test('shared platform changes ignore unrelated postbacks before updating dashboard selection', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const handler = server.match(/    protected void ddlSharedPlatform_SelectedIndexChanged\([^)]*\)\s*\{([\s\S]*?)\r?\n    \}/);
    assert.ok(handler);
    assert.match(handler[1], /^\s*string eventTarget = Request\["__EVENTTARGET"\] \?\? string.Empty;\s*if \(!string.Equals\(eventTarget, ddlSharedPlatform.UniqueID, StringComparison.OrdinalIgnoreCase\)\)\s*\{\s*return;\s*\}\s*try\s*\{/);
    assert.match(handler[1], /SetDashboardPlatformSelection\(selectedPlatformTable\)/);
});

test('Summary trends obey date visibility and suppress hover tooltips while preserving accessible comparisons', () => {
    const definition = source.match(/        function renderSummaryWeeklyTrend\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    assert.match(definition[0], /<%= ShowSummaryTrends \? "true" : "false" %>/);
    for (const visible of [false, true]) {
        const context = vm.createContext({ escapeHtml: value => String(value) });
        vm.runInContext(definition[0].replace('<%= ShowSummaryTrends ? "true" : "false" %>', String(visible)), context);
        for (const trend of [
            { Direction: 'up', Tone: 'bad', Display: '1' },
            { Direction: 'down', Tone: 'good', Display: '2' },
            { Direction: 'flat', Tone: 'neutral', Display: '0' },
            { Direction: 'unavailable', Tone: 'unavailable', Display: 'N/A' }
        ]) {
            trend.Tooltip = 'Current versus the estimated count seven days earlier.';
            const html = context.renderSummaryWeeklyTrend(trend);
            if (visible) {
                assert.match(html, /class="cmf-weekly-trend /);
                assert.match(html, /title=""/, 'An empty title suppresses both the trend tooltip and inherited card tooltips.');
                assert.match(html, /aria-label="Current versus the estimated count seven days earlier\."/);
            }
            else assert.equal(html, '');
        }
        assert.equal(context.renderSummaryWeeklyTrend(null), '');
        assert.equal(context.renderSummaryWeeklyTrend({ Display: '' }), '');
    }
});

test('CMF summary cards and drilldowns match component Open and Impl Verified status buckets', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const summary = server.slice(server.indexOf('private void PopulateHomeCmfSummaryTables('));
    for (const column of ['ImplementedCount', 'ImplementedDup']) {
        assert.match(summary, new RegExp("status IN \\('implemented','verified','future'\\) THEN 1 ELSE 0 END\\) AS " + column));
    }
    for (const column of ['PendingCount', 'PendingDup']) {
        assert.match(summary, new RegExp("status = 'open' THEN 1 ELSE 0 END\\) AS " + column));
    }
    assert.match(summary, /componentSourceSql,\s*"status IN \('implemented','verified','future'\)"/);
    assert.match(summary, /componentSourceSql,\s*"status = 'open'"/);
    const drilldown = server.match(/    public static SummaryIssueLinksResponse GetSummaryCardIssueLinks\([^)]*\)[\s\S]*?\r?\n    \}/);
    assert.ok(drilldown);
    assert.match(drilldown[0], /src.status, ''\)\)\)\) IN \('implemented', 'verified', 'future'\)/);
    assert.match(drilldown[0], /src.status, ''\)\)\)\) = 'open'/);
    assert.match(source, /Calculated as count where status is implemented, verified, or future\./);
    assert.match(source, /CMFs whose status is open\./);
    const trend = fs.readFileSync(path.join(__dirname, '..', '..', 'App_Code', 'CmfSummaryTrendService.cs'), 'utf8');
    assert.match(trend, /status IN \('implemented','verified','future'\) THEN 1 END\) AS current_implemented/);
    assert.match(trend, /status = 'open' THEN 1 END\) AS current_open/);
    assert.match(trend, /status IN \('implemented','verified','future','complete','rejected'\)/);
    assert.match(trend, /status IN \('complete','rejected','implemented','verified','future'\)/);
});

test('OEM summary and drilldowns group future with Implemented instead of Open', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const summary = server.match(/    private void PopulateOverallOemSummary\([^)]*\)[\s\S]*?\r?\n    \}/);
    const drilldown = server.match(/    private DataTable GetOemSummaryModalData\([^)]*\)[\s\S]*?\r?\n    \}/);
    assert.ok(summary);
    assert.ok(drilldown);
    assert.match(summary[0], /status_norm NOT IN \('complete', 'rejected', 'implemented', 'future'\)/);
    assert.match(summary[0], /status_norm IN \('implemented', 'future'\)/);
    assert.match(drilldown[0], /issue_src.status, ''\)\)\)\) NOT IN \('complete', 'rejected', 'implemented', 'future'\)/);
    assert.match(drilldown[0], /issue_src.status, ''\)\)\)\) IN \('implemented', 'future'\)/);
});

test('shared tables and Issue List include future in implementation buckets and visibility', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const summary = server.match(/    private void PopulateHomeCmfSummaryTables\([^)]*\)[\s\S]*?\r?\n    \}/);
    const milestone = server.match(/    private void PopulateMilestoneWiseComponentSummary\([^)]*\)[\s\S]*?\r?\n    \}/);
    const issueGrid = server.match(/    private void BindIssueGridFromDataTable\([^)]*\)[\s\S]*?\r?\n    \}/);
    assert.ok(summary);
    assert.ok(milestone);
    assert.ok(issueGrid);
    for (const table of [summary[0], milestone[0]]) {
        assert.match(table, /status IN \('open','implemented','verified','future'\)/);
        assert.match(table, /status IN \('implemented','verified','future'\) AND cmf_request = 'cmf_ok'/);
        assert.doesNotMatch(table, /status IN \('(?:open',')?implemented','verified'\)/);
    }
    assert.match(summary[0], /status IN \('implemented','verified','future'\) AND cmf_request = 'cmf_duplicate'/);
    assert.match(server, /string.Equals\(statusNorm, "future", StringComparison.OrdinalIgnoreCase\)/);
    assert.match(server, /modalQuery.Append\("AND status IN \('implemented', 'verified', 'future'\)"\)/);
    assert.match(issueGrid[0], /status == "implemented" \|\| status == "verified" \|\| status == "future"/);
    assert.match(server, /\? "\(status IN \('open', 'implemented', 'future'\) OR/);
    assert.match(server, /: "status IN \('open', 'implemented', 'future'\)";/);
    assert.match(server, /" AND status in \('open','implemented','future'\) "/);
});

test('all live implementation count predicates and component drilldowns include future', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const active = server.split(/\r?\n/).filter(line => !/^\s*\/\//.test(line)).join('\n');
    assert.doesNotMatch(active, /\bstatus\s+IN\s*\(\s*'(?:open'\s*,\s*')?implemented'\s*,\s*'verified'\s*\)/i);
    assert.doesNotMatch(active, /\bstatus\s+IN\s*\(\s*'open'\s*,\s*'implemented'\s*\)/i);
    assert.doesNotMatch(active, /\[status\]\s*=\s*'implemented'/i);
    assert.doesNotMatch(active, /GetDistinctDrivers\(platformTable, "open", "implemented"(?:, "verified")?\)/);
    assert.match(active, /DataTable dt = GetCMFIssuesData\(component, driver, issueType\);/);
    for (const name of ['BindCMFIssues', 'GetCMFIssuesData']) {
        const method = active.match(new RegExp('    private \\S+ ' + name + '\\([^)]*\\)[\\s\\S]*?(?=\\n    (?:private|protected|public) |$)'));
        assert.ok(method, name);
        assert.equal((method[0].match(/status IN \('implemented','verified','future'\)/g) || []).length, 6);
        assert.match(method[0], /cmf_request = 'cmf_duplicate'/);
        assert.match(method[0], /cmf_request IN \('cmf_ok', 'cmf_duplicate'\)/);
        assert.match(method[0], /cmf_request = 'cmf_ok'/);
        assert.match(method[0], /status IN \('open'\)/);
    }
});

test('analytics summaries and count answers group future with Implemented', context => {
    const { spawnSync } = require('node:child_process');
    const script = path.join(__dirname, '..', 'analytics_chatbot.py');
    const result = spawnSync(process.env.CMF_TEST_PYTHON || 'python', ['-c', `
import ast
import collections
import pathlib
import sys

tree = ast.parse(pathlib.Path(sys.argv[1]).read_text(encoding="utf-8-sig"))
names = {"_extract_status_tokens", "_summary_message", "_deterministic_rag_answer"}
helpers = ast.Module(body=[node for node in tree.body if isinstance(node, ast.FunctionDef) and node.name in names], type_ignores=[])
scope = {"HAS_PANDAS": False, "_extract_platform_tokens": lambda prompt: [], "_is_graph_request": lambda prompt: False, "_is_count_question": lambda prompt: True}
exec(compile(helpers, str(sys.argv[1]), "exec"), scope)
statuses = ["future", " Future ", "implemented", "open", "complete", "rejected"]
rows = [{"status": status} for status in statuses]
fallback = scope["_summary_message"](rows)
for expected in ["Total issues analyzed: 6", "Open: 1", "Implemented: 3", "Closed (complete/rejected): 2"]:
    assert expected in fallback, fallback

class Mask(list):
    def sum(self):
        return sum(self)
    def __invert__(self):
        return Mask(not value for value in self)

class Series(list):
    @property
    def str(self):
        return self
    def fillna(self, value):
        return Series(value if item is None else item for item in self)
    def astype(self, kind):
        return Series(kind(item) for item in self)
    def strip(self):
        return Series(item.strip() for item in self)
    def lower(self):
        return Series(item.lower() for item in self)
    def value_counts(self):
        return collections.Counter(self)
    def isin(self, values):
        return Mask(item in values for item in self)
    def __eq__(self, value):
        return Mask(item == value for item in self)

class Frame:
    columns = ["status"]
    def __len__(self):
        return len(statuses)
    def __getitem__(self, column):
        assert column == "status"
        return Series(statuses)

scope["HAS_PANDAS"] = True
frame = Frame()
summary = scope["_summary_message"](frame)
for expected in ["Total issues analyzed: 6", "Open: 1", "Implemented: 3", "Closed (complete/rejected): 2"]:
    assert expected in summary, summary
for status, count in [("implemented", 3), ("open", 1), ("pending", 1), ("future", 2)]:
    message, image = scope["_deterministic_rag_answer"](frame, "How many " + status + " issues?", None, None, None, "")
    assert "- " + status + ": " + str(count) + " records" in message, message
    assert image == ""
print("Analytics future-status grouping passed for both summary paths and count answers.")
`, script], { encoding: 'utf8', env: { ...process.env, PYTHONDONTWRITEBYTECODE: '1' } });
    if (result.error && result.error.code === 'ENOENT') {
        context.skip('Python interpreter unavailable; set CMF_TEST_PYTHON to run analytics regressions.');
        return;
    }
    assert.ifError(result.error);
    assert.equal(result.status, 0, result.stderr || result.stdout);
    assert.match(result.stdout, /Analytics future-status grouping passed/);
});

test('all Open percentage numerators and their drilldowns use the Summary Open bucket', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const percentages = Array.from(server.matchAll(/AS CMFOpenPercentage/g));
    assert.equal(percentages.length, 6);
    for (const match of percentages) {
        const start = Math.max(server.lastIndexOf('100.0 * SUM(CASE', match.index), server.lastIndexOf('ELSE CAST(ROUND(', match.index));
        assert.ok(start >= 0);
        const numerator = server.slice(start, match.index);
        assert.equal((numerator.match(/status(?:_norm)? NOT IN\s*\('complete', 'rejected', 'implemented', 'future'\)/g) || []).length, 2);
        assert.doesNotMatch(numerator, /status(?:_norm)? NOT IN\s*\('complete', 'rejected'\)/);
    }
    for (const name of ['GetDesignSummaryModalData', 'GetIngredientSummaryModalData']) {
        const method = server.match(new RegExp('    private DataTable ' + name + '\\([^)]*\\)[\\s\\S]*?\\r?\\n    \\}'));
        assert.ok(method);
        assert.match(method[0], /case "trg4":[\s\S]*?status NOT IN\('complete', 'rejected', 'implemented', 'future'\)/);
    }
    assert.match(source, /Calculated as count where status is implemented, verified, or future\./);
    assert.match(source, /CMFs whose status is open\./);
});

test('all summary metrics use same-weekday scoped estimates and TPT subtracts whole-day headlines', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const summary = server.slice(server.indexOf('private void PopulateHomeCmfSummaryTables('));
    assert.match(summary, /componentSourceSql = BuildDashboardComponentSourceSql\(platformTable, true\)/);
    assert.match(summary, /balanceTrends = CmfSummaryTrendService\.LoadBalanceEstimates\(\s*con, componentSourceSql, DateTime.Today\)/);
    assert.match(summary, /tptTrends = CmfSummaryTrendService\.LoadTptEstimates\(\s*con, componentSourceSql, DateTime.Today\)/);
    for (const [label, headline] of [['Total CMFs', 'total'], ['Closed', 'closed'], ['Implemented', 'implemented'], ['Open', 'pending']]) {
        const fact = summary.match(new RegExp('Label = "' + label + '",([\\s\\S]*?)\\n                    \\}\\);'));
        assert.ok(fact, label + ' summary card remains defined');
        assert.ok(fact[1].includes('WeeklyTrend = balanceTrends["' + label + '"].WithCurrentCount(' + headline + ')'));
    }
    for (const [label, headline, trend] of [['CMF Disposition TPT', 'dispositionTpt', 'dispositionTrend'],
        ['CMF Resolution TPT', 'resolutionTpt', 'resolutionTrend'], ['CMF Overall TPT', 'overallTpt', 'overallTrend']]) {
        assert.ok(summary.includes('tptTrends["' + label + '"].WithCurrentTpt(' + headline + ')'));
        const fact = summary.match(new RegExp('Label = "' + label + '",([\\s\\S]*?)\\n                    \\}\\);'));
        assert.ok(fact, label + ' summary card remains defined');
        assert.ok(fact[1].includes('WeeklyTrend = ' + trend));
        assert.ok(fact[1].includes('FormatTptTrendNote(' + headline + ' - decimal.ToInt32(' + trend + '.PreviousValue.Value))'));
    }
    assert.doesNotMatch(summary, /weeklyTrends|dispositionThisWeek|resolutionThisWeek|overallThisWeek|CROSS JOIN wk/);
    assert.ok(summary.includes('CmfSummaryTrendService.LoadPendingEstimate('));
});

test('hover tooltips omit click instructions without removing sorting handlers', () => {
    const sorting = fs.readFileSync(path.join(__dirname, '..', 'cmf-portal-field-filter.js'), 'utf8');
    assert.doesNotMatch(source, /\bclick\s+to\b/i);
    assert.doesNotMatch(sorting, /\bclick\s+to\b/i);
    assert.match(sorting, /th\.addEventListener\('click'/);
    new vm.Script(sorting);
});

test('Pending summary tooltips omit oldest-age explanations while retaining the visible age', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const pending = server.match(/Label = "Pending",[\s\S]*?\r?\n\s*\}\);/);
    assert.ok(pending);
    assert.match(pending[0], /Note = oldestPendingAgeDays\.HasValue\s*\? "Oldest: "/);
    assert.match(pending[0], /ConstituentTooltip = pendingConstituentLines\.Count > 0\s*\? string\.Join\("\\n", pendingConstituentLines\.ToArray\(\)\)\s*: "No pending constituent counts in this scope\."/);
});

test('Overall and platform quick links open the old CMF portal in a new tab', () => {
    const menus = Array.from(source.matchAll(/<div class="overall-quick-links" aria-label="(?:Overall|Platform) quick links">([\s\S]*?)<\/div>/g));
    assert.equal(menus.length, 3);
    for (const menu of menus) {
        assert.match(menu[1], /<a class="modern-button overall-quick-link-btn" href="https:\/\/gfxeet\.intel\.com\/CMF_Web_portal\.aspx" target="_blank" rel="noopener noreferrer">Old CMF Portal<\/a>/);
    }
});

test('summary cards parenthesize duplicate notes and omit zero duplicates when the main count is zero', () => {
    const definition = source.match(/        function formatSummaryFactValueAndNote\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    const context = vm.createContext({});
    vm.runInContext(definition[0], context);
    for (const [value, note, expectedValue, expectedNote] of [
        [0, '0 duplicates', '0', ''],
        ['0', '0 duplicates', '0', ''],
        [' 0 ', ' 0 duplicates ', ' 0 ', ''],
        ['1', '0 duplicates', '1', '(0 duplicates)'],
        ['21', '9 duplicates', '21', '(9 duplicates)'],
        ['0', '2 duplicates', '0', '(2 duplicates)'],
        ['2', '1 duplicate', '2', '(1 duplicate)'],
        ['1,001', '1,000 duplicates', '1,001', '(1,000 duplicates)'],
        ['21', '(9 duplicates)', '21', '(9 duplicates)'],
        ['0', 'Oldest: 18 days', '0', 'Oldest: 18 days'],
        ['0', 'days | No completed records', '0 days', 'No completed records'],
        ['0', '', '0', '']
    ]) {
        const result = context.formatSummaryFactValueAndNote(value, note);
        assert.equal(result.valueText, expectedValue);
        assert.equal(result.noteText, expectedNote);
    }
});

test('non-TPT summary cards place duplicate notes beneath values and trends in the footer', () => {
    const definition = source.match(/        function renderOverallSummaryFacts\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    const formatter = source.match(/        function formatSummaryFactValueAndNote\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    assert.ok(formatter);
    for (const hostId of ['homeOverallSummaryFactsCore', 'homeSpecificSummaryFactsDashboardCore', 'homeSpecificSummaryFactsCmfCore']) {
        for (const display of ['1', '0', '']) {
            const cards = [];
            const host = { innerHTML: '', appendChild: card => cards.push(card) };
            const context = vm.createContext({
                document: {
                    getElementById: () => host,
                    createElement: () => ({ innerHTML: '', attributes: {},
                        setAttribute(name, value) { this.attributes[name] = value; }, addEventListener() {} })
                },
                shouldRenderOverallSummaryFact: () => true,
                renderValueWithDaysSuffix: value => String(value),
                escapeHtml: value => String(value),
                getOverallSummaryToneClass: () => 'tone',
                buildOverallSummaryFactTooltip: () => 'Summary details',
                normalizeSummaryIssueMetricKey: label => label.toLowerCase(),
                renderSummaryWeeklyTrend: trend => trend && trend.Display ? '<span class="cmf-weekly-trend">' + trend.Display + '</span>' : ''
            });
            vm.runInContext(formatter[0], context);
            vm.runInContext(definition[0], context);
            context.renderOverallSummaryFacts({ SummaryFacts: [
                { Label: 'Open', Value: '21', Note: '9 duplicates', WeeklyTrend: { Display: display } },
                { Label: 'Pending', Value: '6', Note: 'Oldest: 18 days', WeeklyTrend: { Display: display } },
                { Label: 'Pending', Value: '6', Note: '', WeeklyTrend: { Display: display } }
            ] }, hostId);
            assert.equal(cards.length, 3);
            assert.match(cards[0].innerHTML, /class="cmf-summary-value-stack"><div class="ccip-summary-fact-value">21<\/div><div class="ccip-summary-fact-note">\(9 duplicates\)<\/div><\/div>/);
            assert.match(cards[1].innerHTML, /class="cmf-summary-value-stack"><div class="ccip-summary-fact-value">6<\/div><div class="ccip-summary-fact-note">Oldest: 18 days<\/div><\/div>/);
            assert.match(cards[2].innerHTML, /class="ccip-summary-fact-value">6<\/div>/);
            assert.doesNotMatch(cards[2].innerHTML, /cmf-summary-value-stack|CMF pending table/);
            for (const card of cards) {
                assert.equal(card.attributes.title, 'Summary details');
                assert.doesNotMatch(card.attributes['aria-label'], /\bclick\s+to\b/i);
                assert.equal(card.attributes.role, 'button');
                assert.equal(card.attributes.tabindex, '0');
                if (display) assert.ok(card.innerHTML.endsWith('<div class="ccip-summary-fact-note"><span class="cmf-weekly-trend">' + display + '</span></div>'));
                else assert.doesNotMatch(card.innerHTML, /cmf-weekly-trend|N\/A/);
            }
        }
    }
});

test('Overall and platform summary cards are interactive and show tooltips only for positive counts', () => {
    const definition = source.match(/        function renderOverallSummaryFacts\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    const formatter = source.match(/        function formatSummaryFactValueAndNote\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    assert.ok(formatter);
    for (const hostId of ['homeOverallSummaryFactsCore', 'homeSpecificSummaryFactsDashboardCore', 'homeSpecificSummaryFactsCmfCore']) {
        const cards = [];
        const opened = [];
        const host = { set innerHTML(value) { cards.length = 0; }, appendChild: card => cards.push(card) };
        const context = vm.createContext({
            document: {
                getElementById: id => id === hostId ? host : null,
                createElement: () => ({ innerHTML: '', attributes: {}, listeners: {},
                    setAttribute(name, value) { this.attributes[name] = value; },
                    addEventListener(name, callback) { this.listeners[name] = callback; } })
            },
            shouldRenderOverallSummaryFact: () => true,
            renderValueWithDaysSuffix: value => String(value),
            escapeHtml: value => String(value),
            getOverallSummaryToneClass: () => 'tone-total',
            buildOverallSummaryFactTooltip: () => 'Summary details',
            normalizeSummaryIssueMetricKey: label => label.toLowerCase(),
            renderSummaryWeeklyTrend: () => '<span>0</span>',
            openSummaryIssueLinksPopup: (key, label) => opened.push([key, label])
        });
        vm.runInContext(formatter[0], context);
        vm.runInContext(definition[0], context);
        for (const value of [0, '0', ' 0 ', '0,000', 1, '1,234', 0]) {
            const positive = Number(String(value).replace(/,/g, '').trim()) > 0;
            const labels = ['Total CMFs', 'Closed', 'Implemented', 'Open', 'CMF Pending'];
            context.renderOverallSummaryFacts({ SummaryFacts: labels.map(Label => ({ Label, Value: value, Note: '2 duplicates' })) }, hostId);
            assert.equal(cards.length, labels.length);
            cards.forEach((card, index) => {
                assert.equal(card.attributes.title, positive ? 'Summary details' : undefined);
                assert.match(card.className, /tone-total/);
                assert.equal(card.className.includes('ccip-summary-zero'), !positive);
                assert.equal(card.className.includes('ccip-summary-clickable'), positive);
                if (positive) {
                    assert.equal(card.attributes.role, 'button');
                    assert.equal(card.attributes.tabindex, '0');
                    for (const event of [
                        { type: 'click' }, { type: 'keydown', key: 'Enter' },
                        { type: 'keydown', key: ' ' }, { type: 'keydown', key: 'Spacebar' }
                    ]) {
                        let prevented = false;
                        card.listeners[event.type]({ key: event.key, preventDefault() { prevented = true; } });
                        assert.ok(prevented);
                        assert.deepEqual(opened.pop(), [labels[index].toLowerCase(), labels[index]]);
                    }
                    card.listeners.keydown({ key: 'Escape' });
                    assert.equal(opened.length, 0);
                } else {
                    assert.equal(card.attributes.role, undefined);
                    assert.equal(card.attributes.tabindex, undefined);
                    assert.equal(card.attributes['aria-label'], 'Summary details');
                    assert.deepEqual(Object.keys(card.listeners), []);
                }
            });
        }
    }
    assert.match(source, /\.overall-summary-facts \.overall-summary-fact\.ccip-summary-clickable:hover/);
    assert.match(source, /\.overall-summary-facts \.overall-summary-fact\.ccip-summary-zero \{\s*cursor: default;/);
});

test('Overall and platform TPT cards align legends beneath values and trends in the footer', () => {
    const definition = source.match(/        function renderOverallTptBoxes\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    for (const hostId of ['homeOverallSummaryTptInline', 'homeSpecificSummaryFactsDashboardTptInline', 'homeSpecificSummaryFactsCmfTptInline']) {
        assert.match(source, new RegExp('#' + hostId + ' \\.overall-tpt-value[^{}]*\\{\\s*font-size: 30px;\\s*line-height: 1\\.05;'));
        assert.match(source, new RegExp('#' + hostId + ' \\.overall-tpt-legend[^{}]*\\{\\s*font-size: 10px;\\s*line-height: 1\\.2;'));
        assert.match(source, new RegExp('#' + hostId + ' \\.overall-tpt-trend[^{}]*\\{\\s*display: flex;\\s*justify-content: center;\\s*align-self: end;\\s*min-height: 14px;'));
        const host = { id: hostId, innerHTML: '', querySelectorAll: () => [] };
        const context = vm.createContext({
            document: { getElementById: () => host },
            findTptFactByLabel: (facts, pattern) => facts.find(fact => pattern.test(fact.Label)),
            escapeHtml: value => String(value),
            getLegacyTptValueToneClass: () => 'tone',
            buildTptColorLegend: kind => '<div class="overall-tpt-legend">' + kind + ' legend</div>',
            renderSummaryWeeklyTrend: trend => trend.Display ? '<span class="cmf-weekly-trend">' + trend.Display + '</span>' : ''
        });
        vm.runInContext(definition[0], context);
        for (const display of ['50%', '0%', '', null]) {
            const metrics = [['disposition', '3'], ['resolution', '16'], ['overall', '41']];
            context.renderOverallTptBoxes(metrics.map(([kind, value]) => ({
                Label: 'CMF ' + kind + ' TPT', Value: value,
                WeeklyTrend: display === null ? null : { Display: display }
            })), hostId);
            for (const [kind, value] of metrics) {
                const card = host.innerHTML.split('data-tpt-kind="' + kind + '"')[1].split('<div class="overall-tpt-box"')[0];
                const legend = '<div class="overall-tpt-legend">' + kind + ' legend</div>';
                const trend = display ? '<span class="cmf-weekly-trend">' + display + '</span>' : '';
                assert.ok(card.includes('>' + value + ' <span'));
                assert.ok(card.includes(legend + '</div><div class="overall-tpt-trend">' + trend + '</div>'));
                assert.match(card, /cmf-summary-value-stack/);
                if (!display) assert.doesNotMatch(card, /cmf-weekly-trend|N\/A/);
            }
        }
    }
});

test('detail and insights modes expose the content area and hide recommendation sections', () => {
    const { context, elements } = createDrawer();
    for (const mode of ['details', 'insights']) {
        context.setCmfDrawerMode(mode);
        assert.equal(elements.get('cmfDecisionDetailsBody').classList.contains('cmf-rec-hidden'), false);
        assert.equal(elements.get('cmfAssistantRecommendationSection').classList.contains('cmf-rec-hidden'), true);
        assert.equal(elements.get('cmfAssistantQualityAssessment').classList.contains('cmf-rec-hidden'), true);
    }
    context.setCmfDrawerMode('recommendation');
    assert.equal(elements.get('cmfDecisionDetailsBody').classList.contains('cmf-rec-hidden'), true);
    assert.equal(elements.get('cmfAssistantRecommendationSection').classList.contains('cmf-rec-hidden'), false);
    assert.equal(elements.get('cmfAssistantQualityAssessment').classList.contains('cmf-rec-hidden'), false);
});

test('Pending Insights displays its response outside the permanently hidden legacy panel', async () => {
    const { context, elements, requests } = createDrawer({ Success: true, Summary: '- Review visible sightings' });
    context.openCmfPendingInsights();
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(elements.get('cmfDecisionDetailsBody').classList.contains('cmf-rec-hidden'), false);
    assert.equal(elements.get('cmfDecisionDetailsBody').innerHTML, 'Review visible sightings');
    assert.equal(elements.get('cmfRecEvidence').innerHTML, '');
    assert.equal(elements.get('cmfRecDrawer').classList.contains('show'), true);
    assert.equal(requests[0].url, 'CMF_Web_portal.aspx/GetCmfPendingListInsights');
    assert.equal(requests[0].body.platform, 'CMF_OVERALL_ALL_COMPONENTS_TABLE');
    assert.equal(requests[0].body.rowsContext, 'Filtered visible sightings');
});

test('Pending Insights service errors remain visible', async () => {
    const { context, elements } = createDrawer({ Success: false, Message: 'Insights service unavailable' });
    context.openCmfPendingInsights();
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(elements.get('cmfDecisionDetailsBody').textContent, 'Insights service unavailable');
    assert.equal(elements.get('cmfDecisionDetailsBody').classList.contains('cmf-rec-hidden'), false);
});

test('Pending impact details display their response in the visible detail area', async () => {
    const { context, elements, requests } = createDrawer({ Success: true, Evidence: 'Customer impact evidence' });
    context.openCmfPendingImpactModal('123', 'Test issue', 'memory', '', 'Impact', '', '', '', '', '');
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(elements.get('cmfDecisionDetailsBody').innerHTML, 'Customer impact evidence');
    assert.equal(elements.get('cmfDecisionDetailsBody').classList.contains('cmf-rec-hidden'), false);
    assert.equal(elements.get('cmfAssistantRecommendationSection').classList.contains('cmf-rec-hidden'), true);
    assert.equal(requests[0].url, 'CMF_Web_portal.aspx/GetCmfPendingImpactDetails');
    assert.equal(requests[0].body.cpId, '123');
});

test('AI CMF Assistant formats scores in threshold-safe 0.5 steps, humanizes occurrence, and deduplicates metric cards', () => {
    const helperContext = vm.createContext({
        escapeHtml: text => String(text || '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
    });
    for (const name of [
        'normalizeDimensionScore', 'normalizeWeightedCmfScore', 'formatWeightedCmfScore',
        'humanizeCmfOccurrenceFactor', 'buildDistinctClientMetricFactor',
        'extractBriefCmfContributingFactor', 'buildCmfMetricDisplayName',
        'getCmfMetricScoreClass', 'renderCmfMetricChips', 'renderAssistantRichText'
    ]) {
        const definition = source.match(new RegExp(
            '        function ' + name + '\\([^)]*\\) \\{[\\s\\S]*?\\r?\\n        \\}'
        ));
        assert.ok(definition, name + ' must be defined');
        vm.runInContext(definition[0], helperContext);
    }

    // 3.45 is in CMF_REVIEW (< 3.50 on 4-point scale) so it must snap to '3.25', never '3.5'
    assert.equal(helperContext.formatWeightedCmfScore(3.45), '3.25');
    assert.equal(helperContext.formatWeightedCmfScore(3.50), '3.5');
    assert.equal(helperContext.formatWeightedCmfScore(4.0), '4');
    assert.equal(helperContext.formatWeightedCmfScore(2.70), '2.5');
    assert.equal(helperContext.formatWeightedCmfScore(1.0), '1');

    // Raw database occurrence category is humanized
    assert.equal(
        helperContext.extractBriefCmfContributingFactor({
            RuleId: 'O',
            Score: '2',
            Evaluation: 'Contributing factor: very_sporadic_<10%. Evidence: very_sporadic_<10%'
        }),
        'Rare (<10% of tries)'
    );

    // Duplicate phrases across S, D, and CX are automatically differentiated
    const chipsHtml = helperContext.renderCmfMetricChips([
        { RuleId: 'S', RuleName: 'Severity', Score: '4', Evaluation: 'Contributing factor: System hang on TBT plug. Evidence: hang' },
        { RuleId: 'D', RuleName: 'Detection', Score: '5', Evaluation: 'Contributing factor: System hang on TBT plug. Evidence: TBT plug' },
        { RuleId: 'CX', RuleName: 'Customer Experience', Score: '5', Evaluation: 'Contributing factor: System hang on TBT attach. Evidence: hang' }
    ]);
    assert.match(chipsHtml, /Normal USB-C \/ TBT plug-in/);
    assert.match(chipsHtml, /Laptop becomes unusable/);

    // Stray single asterisk on CMF_REVIEW is repaired cleanly
    assert.equal(
        helperContext.renderAssistantRichText('CMF_REVIEW* because of balanced factors.'),
        '<strong>CMF_REVIEW</strong> because of balanced factors.'
    );
});

test('AI CMF Assistant supports CMF_DUPLICATE tag and hides SQA category boxes when all fields are complete', () => {
    const tagNode = { className: '', textContent: '', setAttribute: () => {}, removeAttribute: () => {} };
    const sqaContext = vm.createContext({
        window: {},
        document: { getElementById: id => id === 'cmfAssistantRecTag' ? tagNode : null },
        escapeHtml: text => String(text || '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
    });
    for (const name of [
        'normalizeCmfRecommendationLabel', 'updateCmfAssistantTag',
        'getQualityStateClass', 'formatSqaScoreOutOfTen', 'isSqaCoreField',
        'getSqaFieldScore', 'formatSqaFieldScore', 'normalizeSqaFieldStatusLabel', 'getQualityStatusClass',
        'getSqaStatusCounts', 'renderSqaStatusSummaryRow', 'renderSqaTemplateQualityOverview', 'renderQualityStatusBadge',
        'renderSightingQualityScoreRow',
        'buildSqaCategoryItems', 'renderSqaCategoryCard', 'normalizeSqaDimensionScores',
        'buildIssuesFromQualityFields', 'normalizeSightingQualityAssessment',
        'renderSightingQualityAssessment'
    ]) {
        const definition = source.match(new RegExp(
            '        function ' + name + '\\([^)]*\\) \\{[\\s\\S]*?\\r?\\n        \\}'
        ));
        assert.ok(definition, name + ' must be defined');
        vm.runInContext(definition[0], sqaContext);
    }

    assert.equal(sqaContext.normalizeCmfRecommendationLabel('cmf_duplicate'), 'CMF_DUPLICATE');
    sqaContext.updateCmfAssistantTag('cmf_duplicate');
    assert.equal(tagNode.textContent, 'CMF_DUPLICATE');
    assert.match(tagNode.className, /\bis-duplicate\b/);

    // Main SQA card shows compact Quality Score + View details button without the 3 category boxes
    const sqaHtml = sqaContext.renderSightingQualityAssessment({
        QualityScore: 93,
        Fields: [{ FieldName: 'SoC Stepping', Status: 'Partial', Characteristic: 'SoC stepping not explicitly called out' },
            { FieldName: 'ME SKU', Status: 'Present' }]
    }, {});
    assert.doesNotMatch(sqaHtml, /cmf-sqa-category-grid/);
    assert.match(sqaHtml, /Quality Score: 6\.5\/7/);
    assert.match(sqaHtml, /cmf-sqa-score-pill\s+is-quality-medium/);
    assert.equal(sqaContext.getQualityStateClass(100), 'is-quality-high');
    assert.equal(sqaContext.getQualityStateClass(93), 'is-quality-medium');
    assert.equal(sqaContext.getQualityStateClass(79), 'is-quality-medium');
    assert.equal(sqaContext.getQualityStateClass(50), 'is-quality-medium');
    assert.equal(sqaContext.getQualityStateClass(0), 'is-quality-medium');
    assert.match(sqaHtml, /showSightingQualityDetails\(\)/);
    const assessment = sqaContext.window.CMF_PORTAL.currentSightingQualityAssessment.assessment;
    assert.equal(assessment.fields.length, 1);
    assert.equal(assessment.fields[0].status, 'Partial', 'The scoring status must remain Partial internally');
    assert.equal(sqaContext.getSqaFieldScore('Partial'), 0.5);
    assert.equal(sqaContext.getSqaFieldScore('Present'), 1);
    assert.equal(sqaContext.getSqaFieldScore('Missing'), 0);
    assert.equal(sqaContext.getSqaFieldScore('Conflicting'), 0);
    const row = sqaContext.renderSightingQualityScoreRow(assessment.fields[0]);
    assert.match(row, /0\.5\/1/);
    assert.match(row, /Partial/);
    const overview = sqaContext.renderSqaTemplateQualityOverview(assessment);
    assert.match(overview, /6\.5<span>\/7<\/span>/);
    assert.match(overview, /Partial<\/span><strong>1<\/strong>/);
    assert.match(overview, /sqaScoreGuideTooltip/);
    assert.match(overview, /SQA Scoring Guide/);
    assert.doesNotMatch(overview, /ME SKU/);
    for (let halfPoints = 0; halfPoints <= 14; halfPoints++) {
        const percentage = Math.round(halfPoints / 2 / 7 * 100);
        assert.equal(Number(sqaContext.formatSqaScoreOutOfTen(percentage)), halfPoints / 2);
    }

    // CMF Pending sidebar uses hourglass-half icon instead of clipboard-check
    assert.match(source, /id="lnkNavPendingList"[\s\S]*?fa-hourglass-half/i);

    // Overall Score includes the click-triggered Score to Tag Guide tooltip on the 'i' button
    assert.match(source, /cmf-score-band-tooltip/);
    assert.match(source, /Score to Tag Guide/);
    assert.match(source, /toggleCmfScoreBandTooltip\(event\)/);
    assert.doesNotMatch(source, /\.cmf-assistant-overall-score:hover\s+\.cmf-score-band-tooltip/);
});

test('Impact Summary preserves hyphenated test names and Reasoning preserves bold lead-ins', () => {
    const textContext = vm.createContext({
        escapeHtml: text => String(text || '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
    });
    for (const name of [
        'renderAssistantRichText', 'normalizeImpactFixLine', 'renderImpactSummaryText',
        'extractCmfReasoningText', 'buildCmfModelReasoningBullets'
    ]) {
        const definition = source.match(new RegExp(
            '        function ' + name + '\\([^)]*\\) \\{[\\s\\S]*?\\r?\\n        \\}'
        ));
        assert.ok(definition, name + ' must be defined');
        vm.runInContext(definition[0], textContext);
    }

    const impactHtml = textContext.renderImpactSummaryText(
        "- **Validation & customer blockage:** Lenovo's HLK FVT System - PNP (disable/enable) with IO Before/After reliability test is blocked by BSOD 0x50.\n- **Real-world & program risk:** End users could lose unsaved work."
    );
    assert.match(impactHtml, /System - PNP \(disable\/enable\)/);
    assert.equal((impactHtml.match(/<li>/g) || []).length, 2);

    const reasoningBullets = textContext.buildCmfModelReasoningBullets(
        "**Key risk drivers:** Intel SoundWire driver causes BSOD.\n*Why the score is 4/5:** High severity and 100% repro.",
        {}
    );
    assert.equal(reasoningBullets[0], '**Key risk drivers:** Intel SoundWire driver causes BSOD.');
    assert.equal(reasoningBullets[1], '**Why the score is 4/5:** High severity and 100% repro.');
});

test('AI CMF Assistant drawer places Current Status and Impact Summary between Problem Description and CMF Recommendation with consistent typography', () => {
    const descIdx = source.indexOf('id="cmfAssistantSightingDetails"');
    const fixIdx = source.indexOf('id="cmfAssistantFixStatusSection"');
    const impactIdx = source.indexOf('id="cmfAssistantImpactSection"');
    const recIdx = source.indexOf('id="cmfAssistantRecommendationSection"');
    const sqaIdx = source.indexOf('id="cmfAssistantQualityAssessment"');
    assert.ok(descIdx > 0 && fixIdx > descIdx && impactIdx > fixIdx && recIdx > impactIdx && sqaIdx > recIdx);
    assert.match(source, /<h3>Current Status<\/h3>/);
    assert.match(source, /id="cmfAssistantPromotedId"/);
    assert.match(source, /id="cmfAssistantPromotedHsdLink"/);
    assert.match(source, /\.cmf-assistant-impact-summary\s*\{[\s\S]*?color:\s*#28425c;[\s\S]*?text-align:\s*left;/);
    assert.match(source, /\.cmf-assistant-impact-summary strong\s*\{[\s\S]*?font-size:\s*inherit;[\s\S]*?font-weight:\s*700;/);
    assert.match(source, /\.cmf-score-band-tooltip strong\s*\{[\s\S]*?color:\s*#7dd3fc;/);
});

test('Ask CMF Pulse global assistant includes heartbeat logo, single bottom-right floating launcher with Analyze. Generate. Assist. tooltip, content choices, and feedback controls', () => {
    assert.doesNotMatch(source, /id="cmfPulseHeaderLauncher"/);
    assert.match(source, /id="cmfPulseFloatingLauncher"[^>]*title="Analyze\. Generate\. Assist\."/);
    const launcherCss = source.match(/^    \.cmf-pulse-fab\s*\{([^}]*)\}/m)[1];
    assert.match(launcherCss, /border-radius:\s*8px;/);
    assert.match(launcherCss, /border:\s*2px solid transparent;/);
    assert.match(launcherCss, /background:\s*linear-gradient\(to top right, #0a2540 0%, #0f5ea8 50%, #00a6b2 100%\) padding-box,\s*linear-gradient\(135deg, transparent 44%, #ffffff 50%, transparent 56%\) border-box,\s*linear-gradient\(#ff594d, #ff594d\) border-box;/);
    assert.match(launcherCss, /background-origin:\s*border-box;/);
    assert.match(launcherCss, /background-size:\s*100% 100%, 200% 200%, 100% 100%;/);
    assert.match(launcherCss, /background-position:\s*0 0, 120% 120%, 0 0;/);
    assert.match(launcherCss, /background-repeat:\s*no-repeat, no-repeat, no-repeat;/);
    assert.match(launcherCss, /background-blend-mode:\s*normal, normal, normal;/);
    assert.match(launcherCss, /animation:\s*cmfPulseBorderSheen 4s infinite linear;/);
    assert.match(source, /@keyframes cmfPulseBorderSheen\s*\{\s*from \{ background-position: 0 0, 120% 120%, 0 0; \}\s*to \{ background-position: 0 0, -20% -20%, 0 0; \}/);
    assert.match(launcherCss, /padding:\s*9px 15px;/);
    assert.match(source, /id="cmfPulseDrawer"/);
    assert.match(source, /class="cmf-pulse-icon-option cmf-pulse-heartbeat"/);
    assert.match(source, /<span>Ask CMF Pulse<\/span>/);
    assert.match(source, /id="cmfPulseContentOptions"/);
    assert.match(source, /function submitCmfPulseFeedback\(/);
    assert.match(source, /function uploadCmfPulsePptxTemplate\(/);
    assert.match(source, /ID="fuScoringExcel"/);
    assert.match(source, /ID="btnImportScoringExcel"/);
    assert.match(source, /function openCmfPulseDrawer\(/);
    assert.match(source, /function sendCmfPulsePrompt\(/);
});
