const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const { spawnSync } = require('node:child_process');
const { test } = require('node:test');

const source = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx'), 'utf8');

function createDebugSummaryModal(response) {
    const ids = ['aiDebugSummaryBody', 'btnAiDebugRefresh', 'btnAiDebugCopy'];
    const elements = new Map(ids.map(id => [id, {
        innerHTML: '',
        textContent: '',
        disabled: false,
        classList: { add() {}, remove() {} }
    }]));
    const fetchCalls = [];
    const context = vm.createContext({
        document: { getElementById: id => elements.get(id) },
        window: {},
        fetch: async (url, init) => {
            fetchCalls.push({ url, body: JSON.parse(init.body) });
            return { json: async () => ({ d: response }) };
        },
        escapeHtml: text => text
    });
    const definition = source.match(/        function fetchAiDebugSummary\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    vm.runInContext(definition[0], context);
    context.fetchAiDebugSummary({ issueId: '123', title: 'Screen hang', submittedDate: '2026-11-20', status: 'open', platform: 'CMF_NVL_H_ALL_COMPONENTS_TABLE', forceRefresh: false });
    return { context, elements, fetchCalls };
}

function createSummaryDrawer(response, mode = 'AI issue details', history) {
    const ids = ['aiSummaryBody', 'aiSummaryActions', 'aiSummaryConfidence',
        'aiSummaryStatusBadge', 'aiSummaryChat', 'aiSummaryChatMessages', 'aiSummaryChatInput'];
    const elements = new Map(ids.map(id => [id, {
        innerHTML: '', textContent: '', className: '', style: { display: 'none' }
    }]));
    const messages = [];
    const key = '123_' + mode;
    const context = vm.createContext({
        document: { getElementById: id => elements.get(id) },
        window: { _aiChatStore: history ? { [key]: history } : {} },
        fetch: async () => ({ json: async () => ({ d: response }) }),
        escapeHtml: text => text,
        prepareAiSummaryForDrawer: () => ({ confidence: '', status: 'open' }),
        prepareIssueDetailsForDrawer: text => 'details:' + text,
        updateIssueListConfidenceBadge: () => {},
        getAiStatusClass: () => 'status-open',
        appendAiChatMessage: (role, text) => messages.push({ role, text })
    });
    const definition = source.match(/        function fetchAiSummary\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    vm.runInContext(definition[0], context);
    context.fetchAiSummary({ issueId: '123', status: 'open', mode });
    return { context, elements, messages };
}

test('AI Debug Summary compact modal renders a 1-2 sentence plain-text summary and enables copy', async () => {
    const summary = 'Root cause traced to driver v32.0.101; candidate fix is available and pending customer verification.';
    const { context, elements, fetchCalls } = createDebugSummaryModal({
        Success: true, Summary: summary, IsStale: false, StalenessNote: ''
    });
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(fetchCalls.length, 1);
    assert.equal(fetchCalls[0].url, 'CMF_Web_portal.aspx/GetAiDebugSummary');
    assert.match(elements.get('aiDebugSummaryBody').innerHTML, /ai-debug-summary-text/);
    assert.ok(elements.get('aiDebugSummaryBody').innerHTML.includes(summary));
    assert.doesNotMatch(elements.get('aiDebugSummaryBody').innerHTML, /ai-debug-staleness-note/);
    assert.equal(context.window._aiDebugSummaryText, summary);
    assert.equal(elements.get('btnAiDebugCopy').disabled, false);
});

test('AI Debug Summary compact modal renders the 5-day staleness note when latest activity is stale', async () => {
    const summary = 'Hang reproduced on customer unit; awaiting updated BIOS logs from owner.';
    const note = 'No recent updates — the latest debug entry is older than 5 days (last activity: 2026-11-10, 22 days ago).';
    const { context, elements } = createDebugSummaryModal({
        Success: true, Summary: summary, IsStale: true, StalenessNote: note
    });
    await new Promise(resolve => setImmediate(resolve));
    assert.ok(elements.get('aiDebugSummaryBody').innerHTML.includes(summary));
    assert.match(elements.get('aiDebugSummaryBody').innerHTML, /ai-debug-staleness-note/);
    assert.ok(elements.get('aiDebugSummaryBody').innerHTML.includes(note));
    assert.equal(context.window._aiDebugSummaryText, summary + '\n' + note);
});

test('AI Debug Summary failures display a retryable error instead of a fabricated summary', async () => {
    const { elements } = createDebugSummaryModal({
        Success: false, Message: 'AI Debug Summary could not be generated.'
    });
    await new Promise(resolve => setImmediate(resolve));
    assert.match(elements.get('aiDebugSummaryBody').innerHTML, /could not be generated/);
    assert.match(elements.get('aiDebugSummaryBody').innerHTML, /Retry/);
    assert.equal(elements.get('btnAiDebugCopy').disabled, true);
});

test('issue details keeps its existing renderer and conversation key', async () => {
    const { context, messages } = createSummaryDrawer({ Success: true, Summary: 'Title: Test' }, 'AI issue details');
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(messages[0].text, 'details:Title: Test');
    assert.equal(context.window._aiCurrentIssueId, '123_AI issue details');
});

test('prepareIssueDetailsForDrawer populates structured grid fields without N/A when values are present', () => {
    const context = vm.createContext({
        escapeHtml: text => text
    });
    const definition = source.match(/        function prepareIssueDetailsForDrawer\([^)]*\) \{[\s\S]*?\r?\n        \}/);
    assert.ok(definition);
    vm.runInContext(definition[0], context);

    const summary = '**Issue Details**\n'
        + '- Problem / Issue: System hard hangs under heavy camera and graphics workload.\n'
        + '- Current State: Open with ongoing debug.\n'
        + '- Scenario / Trigger: Plug and unplug USB device while running camera recording.\n'
        + '- Reproduction: 100% on sample units.\n'
        + '- Affected Platform / System: Nova Lake H with Samsung LPDDR5x.\n'
        + '- Environment: Windows 11 24H2 with MRC 160.3.\n'
        + '- Current Investigation: Memory timings and firmware testing in progress.\n'
        + '- Suspected Root Cause: Memory turnaround timing margins.\n'
        + '- Workaround: Lower memory speed to 6400 MT/s.\n'
        + '- Evidence / Logs: Machine check errors observed in uncore PCU.\n\n'
        + '**Linked HSD / CMF Data**\n'
        + '- Promoted ID: 15019951876\n'
        + '- Owner: hsuck\n'
        + '- Fixed Version / Closure: Target MRC 162\n'
        + '- Latest Activity: TAT+5 passed overnight test.';

    const html = context.prepareIssueDetailsForDrawer(summary);
    assert.ok(html.includes('System hard hangs under heavy camera and graphics workload.'));
    assert.ok(html.includes('Open with ongoing debug.'));
    assert.ok(html.includes('Plug and unplug USB device'));
    assert.ok(html.includes('100% on sample units.'));
    assert.ok(html.includes('Nova Lake H with Samsung LPDDR5x.'));
    assert.ok(html.includes('Windows 11 24H2 with MRC 160.3.'));
    assert.ok(html.includes('Memory timings and firmware testing in progress.'));
    assert.ok(html.includes('Memory turnaround timing margins.'));
    assert.ok(html.includes('Lower memory speed to 6400 MT/s.'));
    assert.ok(html.includes('Machine check errors observed in uncore PCU.'));
    assert.ok(html.includes('15019951876'));
    assert.ok(html.includes('hsuck'));
    assert.ok(html.includes('Target MRC 162'));
    assert.ok(html.includes('TAT+5 passed overnight test.'));
    assert.ok(!html.includes('>N/A<'));
});

test('debug summary uses dedicated WebMethod, fetches live HSD forum + comments without OCR or Portal DB, and has no chat', () => {
    const server = fs.readFileSync(path.join(__dirname, '..', '..', 'CMF_Web_portal.aspx.cs'), 'utf8');
    assert.match(server, /public static AiSummaryResponse GetAiDebugSummary\(/);
    assert.match(server, /AiSummaryService\.GenerateIssueSummary\(request, forceRefresh\)/);
    assert.doesNotMatch(server, /BuildIssueSummaryContext\([^)]*,\s*true\)/);
    const service = fs.readFileSync(path.join(__dirname, '..', '..', 'App_Code', 'AiSummaryService.cs'), 'utf8');
    assert.match(service, /EnrichContextForDebugSummary\(/);
    assert.match(service, /HsdPortalService\.FetchArticle\(issueId, forDebugSummary: true\)/);
    assert.match(service, /HsdPortalService\.FetchArticle\(pid, forDebugSummary: true\)/);
    assert.match(service, /BuildStalenessNote\(latestActivityUtc\)/);
    const hsd = fs.readFileSync(path.join(__dirname, '..', '..', 'App_Code', 'HsdPortalService.cs'), 'utf8');
    assert.match(hsd, /if \(!forDebugSummary && !forInsights && HasRecognizableArticleFields\(result\)\)/);
    assert.match(hsd, /MaxDebugSummaryComments = 10/);
    assert.match(hsd, /ExtractLatestSysdebugForumEntries\(/);
    assert.match(hsd, /Discussion Comment #1 \(newest\)/);
});

const compiler = path.join(process.env.WINDIR || 'C:\\Windows', 'Microsoft.NET', 'Framework64', 'v4.0.30319', 'csc.exe');
for (const scope of ['debug', 'quality', 'general']) {
const qualityOnly = scope === 'quality';
const generalOnly = scope === 'general';
test(generalOnly ? 'General Query compiled evidence, comparison, scope and explicit failure gates'
    : qualityOnly ? 'compiled SQA classification and completeness gate' : 'compiled debug assistant isolates forum data, orders recent evidence, and enforces brief output', {
    skip: !fs.existsSync(compiler)
}, () => {
    const root = path.join(__dirname, '..', '..');
    const directory = fs.mkdtempSync(path.join(root, 'App_Data', 'cmf-debug-summary-'));
    const output = path.join(directory, 'Tests.exe');
    try {
        const assemblies = fs.readdirSync(path.join(root, 'bin'))
            .filter(file => file.endsWith('.dll'));
        for (const assembly of assemblies) {
            fs.copyFileSync(path.join(root, 'bin', assembly), path.join(directory, assembly));
        }
        const entry = path.join(directory, 'SightingQualityTests.cs');
        const method = generalOnly ? 'CheckGeneralQueryEvidenceAndFailures'
            : qualityOnly ? 'CheckSightingQualityClassification' : 'CheckDebugSummaryEvidenceAndFormatting';
        fs.writeFileSync(entry, 'public static class SightingQualityTests { public static void Main() { DebugSummaryServiceTests.' + method + '(); '
            + (generalOnly ? 'DebugSummaryServiceTests.CheckPulseContentSectionMapping(); ' : '') + 'System.Console.WriteLine("Focused assistant checks passed."); } }');
        const build = spawnSync(compiler, [
            '/nologo', '/target:exe', '/out:' + output, '/r:System.Web.dll',
            '/r:System.Web.Extensions.dll', '/r:System.Configuration.dll', '/r:System.Data.dll',
            '/r:System.Data.DataSetExtensions.dll', '/r:System.Xml.dll', '/r:System.Net.Http.dll',
            '/r:System.Drawing.dll', '/r:System.Web.Services.dll', '/r:System.Runtime.Caching.dll',
            '/r:' + path.join(path.dirname(compiler), 'WPF', 'WindowsBase.dll'),
            ...assemblies.map(assembly => '/r:' + path.join(root, 'bin', assembly)),
            ...fs.readdirSync(path.join(root, 'App_Code')).filter(file => file.endsWith('.cs'))
                .map(file => path.join(root, 'App_Code', file)),
            path.join(__dirname, 'DebugSummaryServiceTests.cs'),
            '/main:SightingQualityTests', entry
        ], { encoding: 'utf8', timeout: 120000 });
        assert.equal(build.status, 0, build.stdout + build.stderr);
        const run = spawnSync(output, [], { encoding: 'utf8', timeout: 30000,
            env: { ...process.env, GNAI_ENDPOINT: 'REPLACE_TEST_ENDPOINT', GNAI_TOKEN: '' } });
        assert.equal(run.status, 0, run.stdout + run.stderr);
    } finally {
        fs.rmSync(directory, { recursive: true, force: true });
    }
});
}
