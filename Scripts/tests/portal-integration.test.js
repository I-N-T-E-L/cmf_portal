const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { test } = require('node:test');

const source = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx'), 'utf8');

function createPulseFeatures() {
    const elements = new Map();
    const platforms = [];
    const content = [...source.matchAll(/<input type="checkbox" name="cmfPulseContent" value="([^"]+)"([^>]*)\/>/g)].map(match => ({ value: match[1], checked: match[2].includes('checked=') }));
    const context = vm.createContext({ window: {}, document: { createElement: tag => ({ tagName: tag.toUpperCase() }), querySelectorAll: selector => selector.startsWith('.platform-chip') ? platforms : selector.includes(':checked') ? content.filter(checkbox => checkbox.checked) : content, getElementById(id) {
        if (!elements.has(id)) elements.set(id, { value: '', hidden: false, attributes: {}, children: [], querySelectorAll: () => [],
            replaceChildren() { this.children = []; }, appendChild(child) { this.children.push(child); return child; },
            setAttribute(name, value) { this.attributes[name] = value; }, focus() { this.focused = true; } });
        return elements.get(id);
    } } });
    const start = source.indexOf("        window._cmfPulseFeature = 'general';");
    const end = source.indexOf('        function openCmfPulseDrawer(', start);
    assert.ok(start > 0 && end > start);
    vm.runInContext(source.slice(start, end), context);
    return { context, elements, content, platforms, element: id => context.document.getElementById(id) };
}

test('Pulse feature tabs isolate drafts, selection, and PPT controls without issuing requests', () => {
    const view = createPulseFeatures();
    view.element('cmfPulseInput').value = 'General draft';
    view.context.setCmfPulseFeature('ppt');
    assert.equal(view.element('cmfPulsePanel_general').hidden, true);
    assert.equal(view.element('cmfPulsePanel_ppt').hidden, false);
    assert.equal(view.element('cmfPulseTab_ppt').attributes['aria-selected'], 'true');
    assert.equal(view.element('cmfPulseSubmitBtn').textContent, 'Generate');
    assert.equal(view.element('cmfPulseSubmitBtn').hidden, true);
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
    const requests = [];
    const pending = [];
    const messages = [];
    view.context.collectLiveDashboardContext = () => 'Dashboard context';
    view.context.getIssuePendingPlatformValue = () => 'NVL';
    view.context.appendCmfPulseMessage = (...args) => {
        const message = { role: args[0], text: args[1], chart: args[2], pptxUrl: args[3], feedbackPrompt: args[5], feedbackScope: args[6], feature: args[7], slideCount: args[8], isWarning: args[9] };
        messages.push(message);
        return { parentNode: { removeChild() { message.removed = true; } } };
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

test('Pulse suggestions cover supported query, table-export, and comparison features in bounded catalogs', () => {
    for (const [feature, minimum] of [['general', 20], ['trend', 6]]) {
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

test('Pulse PPT examples replace the chip strip with platform-aware generation buttons', () => {
    const view = createPulseFeatures();
    function button(platform, name, visible = true) {
        return { hidden: false, disabled: false, getAttribute: () => platform, querySelector: () => ({ textContent: name }), getClientRects: () => visible ? [{}] : [] };
    }
    view.platforms.push(button('CMF_OVERALL_ALL_COMPONENTS_TABLE', 'Overall'), button('hidden', 'Hidden', false), button('first', 'NVL-H'), button('second', 'NVL-Hx'), button('current', 'PTL'));
    view.context.window.CMF_PORTAL = { currentDashboardPlatform: 'current', overallPlatformTable: 'CMF_OVERALL_ALL_COMPONENTS_TABLE' };
    view.context.setCmfPulseFeature('ppt');
    const input = view.element('cmfPulseInput');
    assert.equal(input.placeholder, 'Type your message . . .');
    assert.equal(input.value, '');
    assert.equal(input.rows, 3);
    assert.equal(input.attributes['data-feature'], 'ppt');
    const examples = view.element('cmfPulseInputExamples');
    assert.deepEqual(examples.children.map(pill => pill.textContent), ['PTL', 'NVL-H', 'NVL-H vs NVL-Hx']);
    assert.ok(examples.children.every(pill => pill.tagName === 'BUTTON' && pill.type === 'button' && pill.className === 'cmf-pulse-input-example' && typeof pill.onclick === 'function' && !pill.disabled));
    input.value = 'Keep this typed report draft';
    view.context.syncCmfPulseComposer();
    assert.equal(input.value, 'Keep this typed report draft');
    view.context.window.CMF_PORTAL.currentDashboardPlatform = 'first';
    view.context.syncCmfPulseComposer();
    assert.equal(input.placeholder, 'Type your message . . .');
    assert.deepEqual(examples.children.map(pill => pill.textContent), ['NVL-H', 'NVL-H vs NVL-Hx']);
    view.platforms.splice(2, 1);
    view.context.syncCmfPulseComposer();
    assert.equal(input.placeholder, 'Type your message . . .');
    assert.deepEqual(examples.children.map(pill => pill.textContent), ['NVL-Hx', 'NVL-Hx vs PTL']);
    view.context.setCmfPulseFeature('general');
    assert.equal(input.rows, 2);
    assert.equal(input.placeholder, 'Ask a CMF question...');
    assert.equal(examples.children.length, 0);
    view.context.setCmfPulseFeature('ppt');
    assert.equal(input.value, 'Keep this typed report draft');
    assert.deepEqual(examples.children.map(pill => pill.textContent), ['NVL-Hx', 'NVL-Hx vs PTL']);
    const start = source.indexOf('<section id="cmfPulsePanel_ppt"');
    const panel = source.slice(start, source.indexOf('<section id="cmfPulsePanel_trend"', start));
    assert.doesNotMatch(panel, /cmf-pulse-chips|sendCmfPulseSuggestion|More suggestions/);
    assert.doesNotMatch(source, /cmf-pulse-input-example-prefix|Suggestions: |\.cmf-pulse-input\[data-feature="ppt"\]::placeholder\s*\{\s*color:\s*transparent/);
    assert.match(source, /\.cmf-pulse-input-examples\s*\{[^}]*flex-wrap:\s*wrap;[^}]*pointer-events:\s*none;[^}]*visibility:\s*hidden/);
    assert.match(source, /\.cmf-pulse-input-example\s*\{[^}]*border-radius:\s*999px/);
    assert.match(source, /\.cmf-pulse-input\[data-feature="ppt"\]:placeholder-shown\s*\+\s*\.cmf-pulse-input-examples\s*\{\s*visibility:\s*visible/);
    assert.match(source, /id="cmfPulseInputExamples" class="cmf-pulse-input-examples" role="group" aria-label="Suggested PowerPoint requests"/);
    const open = source.slice(source.indexOf('        function openCmfPulseDrawer('), source.indexOf('        function closeCmfPulseDrawer('));
    assert.match(open, /input && window\._cmfPulseFeature !== 'ppt'/);
});

test('Pulse PPT typing hint stays at the typing origin and compact platform pills align bottom right', () => {
    assert.match(source, /\.cmf-pulse-input-shell\s*\{[^}]*--cmf-pulse-input-padding-y:\s*8px;[^}]*--cmf-pulse-input-padding-x:\s*11px;[^}]*font-size:\s*12px;[^}]*line-height:\s*1\.45;/);
    assert.match(source, /\.cmf-pulse-input\s*\{[^}]*font-size:\s*inherit;[^}]*line-height:\s*inherit;/);
    assert.match(source, /\.cmf-pulse-input\s*\{[^}]*padding:\s*var\(--cmf-pulse-input-padding-y\) var\(--cmf-pulse-input-padding-x\);/);
    assert.match(source, /\.cmf-pulse-input-examples\s*\{[^}]*align-content:\s*flex-end;[^}]*align-items:\s*center;[^}]*justify-content:\s*flex-end;[^}]*padding:\s*var\(--cmf-pulse-input-padding-y\) var\(--cmf-pulse-input-padding-x\);/);
    assert.match(source, /\.cmf-pulse-input-example\s*\{[^}]*padding:\s*2px 6px;[^}]*font-size:\s*9px;[^}]*line-height:\s*1\.45;/);
    assert.match(source, /\.cmf-pulse-input-example\s*\{[^}]*pointer-events:\s*auto;[^}]*cursor:\s*pointer;/);
    assert.match(source, /button\.cmf-pulse-input-example:focus-visible\s*\{[^}]*outline:/);
});

test('Pulse PPT suggestion buttons submit immediately, preserve selected tables and respect busy state', async () => {
    const view = createPulseConversation();
    view.platforms.push(...['NVL-H', 'NVL-Hx'].map(name => ({ getAttribute: () => name, querySelector: () => ({ textContent: name }), getClientRects: () => [{}] })));
    const input = view.element('cmfPulseInput');
    input.value = 'Saved general draft';
    view.context.setCmfPulseFeature('ppt');
    view.content[0].checked = false;
    const selected = Array.from(view.context.getCmfPulseSelectedContent());
    const examples = view.element('cmfPulseInputExamples');
    for (const pill of examples.children) {
        const requestIndex = view.requests.length;
        const work = pill.onclick();
        assert.equal(view.requests.length, requestIndex + 1);
        assert.equal(view.requests[requestIndex].payload.prompt, 'Create a PowerPoint presentation for this request: ' + pill.textContent);
        assert.deepEqual(view.requests[requestIndex].payload.contentSections, selected);
        assert.equal(input.value, '');
        assert.equal(view.element('cmfPulseSubmitBtn').hidden, true);
        assert.ok(examples.children.every(button => button.disabled));
        await examples.children[0].onclick();
        assert.equal(view.requests.length, requestIndex + 1);
        assert.deepEqual(Array.from(view.context.getCmfPulseSelectedContent()), selected);
        view.complete(requestIndex, { Success: true, HasPptx: true, PptxUrl: 'report.pptx' });
        await work;
    }
    view.context.setCmfPulseFeature('general');
    assert.equal(input.value, 'Saved general draft');
    view.context.setCmfPulseFeature('ppt');
    assert.equal(input.value, '');
    assert.ok(examples.children.every(pill => !pill.disabled));
});

test('Pulse PPT inset Generate follows trimmed input, drafts and local busy state without changing the layout', async () => {
    const view = createPulseConversation();
    const input = view.element('cmfPulseInput');
    const button = view.element('cmfPulseSubmitBtn');
    view.context.setCmfPulseFeature('ppt');
    assert.equal(button.hidden, true);
    assert.equal(button.textContent, 'Generate');
    for (const [value, hidden] of [['  \n ', true], ['Report for NVL-H', false], ['', true], [' Another report ', false]]) {
        input.value = value;
        view.context.syncCmfPulseSubmitButton();
        assert.equal(button.hidden, hidden);
    }
    assert.equal(view.requests.length, 0);
    const work = view.context.sendCmfPulsePrompt();
    assert.match(view.requests[0].payload.prompt, /Another report$/);
    assert.equal(input.value, '');
    assert.equal(button.hidden, true);
    input.value = 'Next report';
    view.context.syncCmfPulseSubmitButton();
    assert.equal(button.hidden, false);
    assert.equal(button.disabled, true);
    await view.context.sendCmfPulsePrompt();
    assert.equal(view.requests.length, 1);
    view.context.setCmfPulseFeature('general');
    assert.equal(button.hidden, false);
    assert.equal(button.disabled, false);
    assert.equal(button.textContent, 'Send');
    view.complete(0, { Success: true, HasPptx: true, PptxUrl: 'report.pptx' });
    await work;
    view.context.setCmfPulseFeature('ppt');
    assert.equal(input.value, 'Next report');
    assert.equal(button.hidden, false);
    assert.equal(button.disabled, false);
    assert.equal(button.textContent, 'Generate');
    view.context.setCmfPulseFeature('trend');
    assert.equal(button.hidden, false);
    assert.equal(button.textContent, 'Generate Graph');
    assert.doesNotMatch(source, /cmfPulseSendBtn|cmf-pulse-send-btn/);
    assert.match(source, /<textarea[^>]*id="cmfPulseInput"[^>]*oninput="syncCmfPulseSubmitButton\(\)"/);
    assert.match(source, /<div class="cmf-pulse-input-shell">\s*<textarea[^>]*>[\s\S]*?id="cmfPulseInputExamples"[^>]*><\/div>\s*<button type="button" id="cmfPulseSubmitBtn"[^>]*onclick="sendCmfPulsePrompt\(\)"/);
    assert.match(source, /\.cmf-pulse-input-shell\s*\{[^}]*position:\s*relative;[^}]*grid-template-columns:\s*minmax\(0, 1fr\) auto;/);
    assert.match(source, /\.cmf-pulse-submit-btn\[data-feature="ppt"\]\s*\{[^}]*position:\s*absolute;[^}]*right:\s*8px;[^}]*bottom:\s*8px;/);
    assert.match(source, /\.cmf-pulse-input\[data-feature="ppt"\]\s*\{\s*padding-bottom:\s*46px;/);
    assert.match(source, /\.cmf-pulse-submit-btn\[hidden\]\s*\{\s*display:\s*none;/);
});

test('Pulse PPT unsupported requests restore the draft and warn only in the conversation without generating a deck', async () => {
    const view = createPulseConversation();
    view.context.setCmfPulseFeature('ppt');
    const input = view.element('cmfPulseInput');
    const button = view.element('cmfPulseSubmitBtn');
    const draft = '  Generate PPT for NVL-H with graphics rows only  ';
    input.value = draft;
    const work = view.context.sendCmfPulsePrompt();
    const message = 'Unsupported request. Enter platform names, select tables using the checkboxes, and generate a PowerPoint report.';
    view.complete(0, { Success: false, UnsupportedRequest: true, Message: message });
    await work;
    assert.equal(input.value, draft);
    assert.equal(input.focused, true);
    assert.equal(input.attributes['aria-invalid'], 'true');
    assert.equal(view.messages.at(-1).text, message);
    assert.equal(view.messages.at(-1).feature, 'ppt');
    assert.equal(view.messages.at(-1).isWarning, true);
    assert.equal(view.messages.filter(item => item.isWarning).length, 1);
    assert.equal(button.hidden, false);
    assert.equal(button.disabled, true);
    assert.equal(view.context.getCmfPulseFeatureState('ppt').history.length, 0);
    assert.ok(!view.messages.some(item => item.pptxUrl));
    await view.context.sendCmfPulsePrompt();
    assert.equal(view.requests.length, 1);
    view.context.setCmfPulseFeature('general');
    assert.equal(input.attributes['aria-invalid'], 'false');
    assert.equal(button.disabled, false);
    view.context.setCmfPulseFeature('ppt');
    assert.equal(input.attributes['aria-invalid'], 'true');
    input.value = 'Generate PPT for NVL-H';
    view.context.syncCmfPulseSubmitButton();
    assert.equal(input.attributes['aria-invalid'], 'false');
    assert.equal(button.disabled, false);
    const retry = view.context.sendCmfPulsePrompt();
    view.complete(1, { Success: true, HasPptx: true, PptxUrl: 'report.pptx' });
    await retry;
    assert.equal(view.messages.at(-1).pptxUrl, 'report.pptx');
    assert.ok(!view.messages.at(-1).isWarning);
    assert.doesNotMatch(source, /cmfPulseRequestFeedback|cmf-pulse-request-feedback|syncCmfPulseRequestFeedback/);
});

test('Pulse PPT unsupported replies preserve newer drafts and stay isolated from other feature tabs', async () => {
    for (const leavePpt of [false, true]) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature('ppt');
        view.element('cmfPulseInput').value = 'Export graphics only';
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
            assert.equal(view.element('cmfPulseInput').value, 'Export graphics only');
            assert.equal(view.element('cmfPulseInput').attributes['aria-invalid'], 'true');
        }
    }
    const backend = fs.readFileSync(path.join(__dirname, '..', '..', 'App_Code', 'CmfGlobalAssistantService.cs'), 'utf8');
    const process = backend.slice(backend.indexOf('public static CmfGlobalAssistantResponse ProcessQuery('));
    assert.ok(process.indexOf('GetPortalPptRequestError(cleanPrompt)') < process.indexOf('LoadDatabaseSnapshots('));
    assert.match(process, /Success = false, UnsupportedRequest = true, Message = requestError/);
});

test('Pulse PPT examples handle an empty or single-platform rail and the active non-dashboard panel', () => {
    const view = createPulseFeatures();
    assert.equal(view.context.getCmfPulsePptExamples(), 'Current platform');
    view.platforms.push({ getAttribute: () => 'only', querySelector: () => ({ textContent: ' WCL ' }), getClientRects: () => [{}] });
    view.context.window.CMF_PORTAL = { currentDashboardPlatform: 'other' };
    view.context.getIssuePendingPlatformValue = () => 'only';
    view.element('<%= lblActiveViewTitle.ClientID %>').textContent = 'Issue List';
    assert.equal(view.context.getCmfPulsePptExamples(), 'WCL');
    view.platforms[0].disabled = true;
    assert.equal(view.context.getCmfPulsePptExamples(), 'Current platform');
});

test('Pulse suggestions apply exact PPT table presets and cannot change an in-flight selection', async () => {
    for (const preset of [['component_summary'], ['design_summary'], ['open_cmf_issues'], ['pending_cmf_review'], ['component_summary', 'design_summary'], ['open_cmf_issues', 'pending_cmf_review'], ['component_summary', 'design_summary', 'open_cmf_issues', 'pending_cmf_review']]) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature('ppt');
        const menu = { open: true };
        view.element('cmfPulsePanel_ppt').querySelectorAll = () => [menu];
        const work = view.context.sendCmfPulseSuggestion('Generate the requested CMF tables.', preset);
        assert.deepEqual(view.requests[0].payload.contentSections, preset);
        assert.equal(menu.open, false);
        await view.context.sendCmfPulseSuggestion('Generate a different CMF table.', ['pending_cmf_review']);
        assert.equal(view.requests.length, 1);
        assert.deepEqual(Array.from(view.context.getCmfPulseSelectedContent()), preset);
        view.complete(0, { Success: true, HasPptx: true, PptxUrl: 'report.pptx' });
        await work;
    }
});

test('Pulse suggestions preserve chosen tables for scope shortcuts and never leak presets to other tabs', async () => {
    for (const feature of ['general', 'ppt', 'trend']) {
        const view = createPulseConversation();
        view.content.forEach(checkbox => { checkbox.checked = checkbox.value === 'design_summary'; });
        view.context.setCmfPulseFeature(feature);
        const work = view.context.sendCmfPulseSuggestion('Compare NVL-H and NVL-S CMF status counts.', feature === 'ppt' ? undefined : ['component_summary']);
        assert.deepEqual(view.requests[0].payload.contentSections, feature === 'ppt' ? ['design_summary'] : null);
        assert.deepEqual(Array.from(view.context.getCmfPulseSelectedContent()), ['design_summary']);
        view.complete(0, { Success: true, Answer: 'CMF status counts' });
        await work;
    }
});

test('Pulse suggestions prepare sighting lookup drafts without sending incomplete requests', async () => {
    const view = createPulseConversation();
    const prompt = 'Show details for CMF sighting ';
    const menu = { open: true };
    view.element('cmfPulsePanel_general').querySelectorAll = () => [menu];
    await view.context.sendCmfPulseSuggestion(prompt, null, true);
    assert.equal(view.requests.length, 0);
    assert.equal(view.element('cmfPulseInput').value, prompt);
    assert.equal(view.element('cmfPulseInput').focused, true);
    assert.equal(view.context.getCmfPulseFeatureState('general').draft, prompt);
    assert.equal(menu.open, false);
    view.context.getCmfPulseFeatureState('general').busy = true;
    await view.context.sendCmfPulseSuggestion('Replace the current query', null, true);
    assert.equal(view.element('cmfPulseInput').value, prompt);
});

test('Pulse feature tabs request checked PPT content only and never leak selections into other views', async () => {
    for (const feature of ['general', 'ppt', 'trend']) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature(feature);
        view.content.forEach(checkbox => { checkbox.checked = ['open_cmf_issues', 'design_summary'].includes(checkbox.value); });
        const work = view.context.sendCmfPulsePrompt('Compare NVL-H and NVL-S');
        const request = view.requests[0].payload;
        assert.deepEqual(request.contentSections, feature === 'ppt' ? ['design_summary', 'open_cmf_issues'] : null);
        assert.equal('templateId' in request, false);
        if (feature === 'ppt') assert.match(request.prompt, /^Create a PowerPoint presentation/);
        else if (feature === 'trend') assert.match(request.prompt, /^Create a trend graph/);
        else assert.equal(request.prompt, 'Compare NVL-H and NVL-S');
        view.complete(0, { Success: true, Answer: feature + ' answer' });
        await work;
        assert.equal(view.messages.at(-1).feature, feature);
        assert.equal(view.context.getCmfPulseFeatureState(feature).history.length, 2);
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
        assert.equal(view.context.getCmfPulseFeatureState(feature).history.at(-1).Text, '');
    }
});

test('Pulse feature tabs preserve AI answers and charts for General Query and Trend Graph', async () => {
    for (const feature of ['general', 'trend']) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature(feature);
        const work = view.context.sendCmfPulsePrompt('Compare the platforms');
        const chart = { Categories: ['NVL-H'] };
        view.complete(0, { Success: true, Answer: 'Requested analysis', HasChart: true, Chart: chart });
        await work;
        assert.equal(view.messages.at(-1).text, 'Requested analysis');
        assert.equal(view.messages.at(-1).chart, chart);
        assert.equal(view.messages.at(-1).feedbackPrompt, 'Compare the platforms');
        assert.equal(view.context.getCmfPulseFeatureState(feature).history.at(-1).Text, 'Requested analysis');
    }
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
    assert.match(pageBackend, /contentSections, BuildPulsePortalTableSections\)/);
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
    assert.match(backend, /CmfPptxDownloadHandler\.RegisterDownload\(System\.Web\.HttpContext\.Current, generatedPptxPath\)/);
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

test('Pulse unsupported replies use a caution icon and muted yellow box without interpreting the reason as markup', () => {
    const definition = source.match(/        function appendCmfPulseMessage\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    const view = createPulseFeatures();
    view.context.document.createElement = tag => ({ tagName: tag.toUpperCase(), attributes: {}, children: [],
        setAttribute(name, value) { this.attributes[name] = value; }, appendChild(child) { this.children.push(child); } });
    view.context.renderIssueDescriptionText = text => 'Normal: ' + text;
    vm.runInContext(definition[0], view.context);
    const reason = 'Unsupported PPT request: <img src=x onerror=alert(1)> No report was generated.';
    const warning = view.context.appendCmfPulseMessage('assistant', reason, null, '', '', '', '', 'ppt', null, true);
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
    const fallback = view.context.appendCmfPulseMessage('assistant', '', null, '', '', '', '', 'ppt', null, true);
    assert.equal(fallback.children[1].textContent, 'Unsupported request. Enter platform names, select tables using the checkboxes, and generate a PowerPoint report.');
    assert.match(source, /\.cmf-pulse-drawer \.cmf-pulse-msg\.is-warning\s*\{[^}]*border:\s*1px solid #d8c780;[^}]*border-radius:\s*6px;[^}]*background:\s*#f4edcf;[^}]*color:\s*#5c512b;/);
});

function createPulsePptxDownload(fetchDownload) {
    const definition = source.match(/        function prepareCmfPulsePptxDownload\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    const listeners = {};
    const attributes = {};
    const revoked = [];
    const blobs = [];
    let observeRemoval;
    let disconnected = false;
    let downloads = 0;
    const link = {
        textContent: 'Download PPTX', href: 'CmfPptxDownload.ashx?token=report',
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
    return { card, link, attributes, revoked, blobs,
        observeRemoval() { observeRemoval(); },
        get downloads() { return downloads; },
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

test('Pulse PPT content rendering creates no feedback controls, handlers or metadata while other responses retain feedback', () => {
    const definition = source.match(/        function appendCmfPulseMessage\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    for (const feature of ['ppt', 'general', 'trend']) {
        for (const pptxUrl of ['', 'report.pptx']) {
            const view = createPulseFeatures();
            const rendered = [];
            const container = view.element('cmfPulseMessages' + (feature === 'general' ? '' : '_' + feature));
            container.appendChild = message => rendered.push(message);
            view.context.document.createElement = tag => ({ tag, style: {}, innerHTML: '', children: [], appendChild(child) { this.children.push(child); } });
            view.context.renderIssueDescriptionText = text => text;
            view.context.escapeHtml = text => String(text);
            const preparedDownloads = [];
            view.context.prepareCmfPulsePptxDownload = (card, url) => preparedDownloads.push({ card, url });
            vm.runInContext(definition[0], view.context);
            const message = view.context.appendCmfPulseMessage('assistant', 'Result', null, pptxUrl, 'report.pptx', 'Original request', 'NVL-H', feature, 6);
            const feedback = message.children.filter(child => child.className === 'cmf-pulse-feedback-bar');
            const isPpt = feature === 'ppt' || !!pptxUrl;
            assert.equal(rendered.length, 1);
            assert.equal(feedback.length, isPpt ? 0 : 1);
            assert.equal(message.children.filter(child => child.className === 'cmf-pulse-pptx-card').length, pptxUrl ? 1 : 0);
            assert.equal(message.className.includes('is-pptx'), !!pptxUrl);
            if (pptxUrl) {
                const card = message.children.find(child => child.className === 'cmf-pulse-pptx-card');
                assert.equal(preparedDownloads.length, 1);
                assert.equal(preparedDownloads[0].card, card);
                assert.equal(preparedDownloads[0].url, pptxUrl);
                assert.match(card.innerHTML, /&#128202; PowerPoint Deck Ready<br/);
                assert.doesNotMatch(card.innerHTML, /Executive PowerPoint Deck Ready/);
            }
            if (isPpt) {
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

test('Pulse PPT content choices persist across tabs without a selection counter and freeze the submitted selection', async () => {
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
    assert.equal(view.messages.at(-1).slideCount, 17);
});

test('Pulse PPT content choices generate with selected sections and blank or whitespace-only report text', async () => {
    for (const text of ['', '   ']) {
        const view = createPulseConversation();
        view.context.setCmfPulseFeature('ppt');
        view.element('cmfPulseInput').value = text;
        const selected = view.content.filter(checkbox => checkbox.checked).map(checkbox => checkbox.value);
        const work = view.context.sendCmfPulsePrompt();
        assert.equal(view.requests.length, 1);
        assert.deepEqual(view.requests[0].payload.contentSections, selected);
        assert.match(view.requests[0].payload.prompt, /^Create a PowerPoint presentation.*current platform.*selected content sections/);
        assert.equal(view.requests[0].payload.platform, 'NVL');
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

test('CMF summary includes future in Implemented and excludes it from Open and their duplicate counts', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    const summary = server.slice(server.indexOf('private void PopulateHomeCmfSummaryTables('));
    for (const column of ['ImplementedCount', 'ImplementedDup']) {
        assert.match(summary, new RegExp("status IN \\('implemented','future'\\) THEN 1 ELSE 0 END\\) AS " + column));
    }
    for (const column of ['PendingCount', 'PendingDup']) {
        assert.match(summary, new RegExp("status NOT IN \\('complete','rejected','implemented','future'\\) THEN 1 ELSE 0 END\\) AS " + column));
    }
    assert.match(summary, /componentSourceSql,\s*"status IN \('implemented','future'\)"/);
    assert.match(summary, /componentSourceSql,\s*"status NOT IN \('complete','rejected','implemented','future'\)"/);
    const drilldown = server.match(/    public static SummaryIssueLinksResponse GetSummaryCardIssueLinks\([^)]*\)[\s\S]*?\r?\n    \}/);
    assert.ok(drilldown);
    assert.match(drilldown[0], /src.status, ''\)\)\)\) IN \('implemented', 'future'\)/);
    assert.match(drilldown[0], /src.status, ''\)\)\)\) NOT IN \('complete', 'rejected', 'implemented', 'future'\)/);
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
    assert.match(source, /Calculated as count where status is implemented or future\./);
    assert.match(source, /CMFs that are not complete, rejected, implemented, or future\./);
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

test('Ask CMF Pulse global assistant includes pulse orb logo, single bottom-right floating launcher with Analyze. Generate. Assist. tooltip, content choices, and feedback controls', () => {
    assert.doesNotMatch(source, /id="cmfPulseHeaderLauncher"/);
    assert.match(source, /id="cmfPulseFloatingLauncher"[^>]*title="Analyze\. Generate\. Assist\."/);
    assert.match(source, /id="cmfPulseDrawer"/);
    assert.match(source, /class="cmf-pulse-orb"/);
    assert.match(source, /<span>Ask CMF Pulse<\/span>/);
    assert.match(source, /id="cmfPulseContentOptions"/);
    assert.match(source, /function submitCmfPulseFeedback\(/);
    assert.match(source, /function uploadCmfPulsePptxTemplate\(/);
    assert.match(source, /ID="fuScoringExcel"/);
    assert.match(source, /ID="btnImportScoringExcel"/);
    assert.match(source, /function openCmfPulseDrawer\(/);
    assert.match(source, /function sendCmfPulsePrompt\(/);
});
