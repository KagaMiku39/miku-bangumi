import assert from 'node:assert/strict'
import {
  chooseExplicitSessionTitle,
  createFreshGoal,
  createHandoffToolGuard,
  prepareGoalHandoff,
  reusedHandoffIsComplete,
  rollbackGoalHandoff,
} from './index.js'

const oldAgent = { id: 'old-session', session: { id: 'old-session' } }
const newAgent = { id: 'new-session', session: { id: 'new-session' } }
const oldGoal = {
  id: 'goal-old',
  revision: 3,
  objective: '持续处理队列，按仓库规则完成需求、测试与复核',
  maxGoalRounds: 100,
  roundsStarted: 7,
  phase: 'active',
  activation: 'armed',
}

function harness(options = {}) {
  const state = new Map()
  if (options.oldGoal !== null) state.set('old-session', { ...(options.oldGoal ?? oldGoal) })
  if (options.newGoal !== undefined) state.set('new-session', { ...options.newGoal })
  const calls = []
  const goals = {
    get(agent) {
      return state.get(agent.id)
    },
    block(agent, ref, reason) {
      if (options.blockFail === true) throw new Error('block failed')
      const current = state.get(agent.id)
      assert.equal(ref.id, current.id)
      assert.equal(ref.revision, current.revision)
      const blocked = {
        ...current,
        revision: current.revision + 1,
        phase: 'blocked',
        activation: 'disarmed',
        blockedReason: reason,
      }
      state.set(agent.id, blocked)
      calls.push({ op: 'block', agent: agent.id, ref, reason })
      return blocked
    },
    create(agent, request) {
      if (options.createFail === true) throw new Error('create failed')
      const created = {
        id: 'goal-new',
        revision: 1,
        objective: request.objective,
        maxGoalRounds: request.maxGoalRounds,
        roundsStarted: 0,
        phase: 'active',
        activation: 'armed',
      }
      state.set(agent.id, created)
      calls.push({ op: 'create', agent: agent.id, request })
      return created
    },
    resume(agent, ref) {
      if (options.resumeFail === true) throw new Error('resume failed')
      const current = state.get(agent.id)
      assert.equal(ref.id, current.id)
      assert.equal(ref.revision, current.revision)
      const resumed = { ...current, revision: current.revision + 1, phase: 'active', activation: 'armed' }
      state.set(agent.id, resumed)
      calls.push({ op: 'resume', agent: agent.id, ref })
      return resumed
    },
  }
  const ctx = {
    get(name) {
      return name === 'goals' ? goals : undefined
    },
    logger: { warn() {} },
  }
  const sessionController = {
    async resolveAgent(sessionId) {
      if (options.newAgentAvailable === false) return { error: { code: 'session/not-found', message: 'not found' } }
      return { agent: sessionId === 'new-session' ? newAgent : undefined }
    },
  }
  return { ctx, goals, state, calls, sessionController }
}

// Explicit titles are used verbatim for the next requirement chain, and only
// duplicates receive a continuation number.
assert.equal(
  chooseExplicitSessionTitle({
    title: '米库追番｜开发 REQ-025 · 数据持久化和可恢复性',
    language: 'zh',
    existingTitles: new Set(),
  }),
  '米库追番｜开发 REQ-025 · 数据持久化和可恢复性',
)
assert.equal(
  chooseExplicitSessionTitle({ title: '新链标题', language: 'zh', existingTitles: new Set(['新链标题']) }),
  '新链标题（续 1）',
)

// An active armed goal is blocked on the old Session and recreated with the
// same objective and round cap on the fresh Session. Blocking happens before
// the new goal is armed, so there is never more than one automatic continuer.
const h = harness()
const bridge = await prepareGoalHandoff(h.ctx, {
  oldAgent,
  sessionController: h.sessionController,
  newSessionId: 'new-session',
  config: { language: 'zh' },
})
assert.equal(bridge.applicable, true)
assert.deepEqual(h.calls.map((call) => call.op), ['block'])
assert.equal(h.state.get('old-session').phase, 'blocked')
assert.equal(h.state.get('old-session').activation, 'disarmed')
assert.equal(h.state.get('old-session').blockedReason.code, 'handed-off')
assert.match(h.state.get('old-session').blockedReason.message, /new-session/)
const outcome = createFreshGoal(bridge, { language: 'zh' }, h.ctx)
assert.equal(outcome.ok, true)
assert.match(outcome.message, /旧 goal goal-old 已标记为已交接/)
assert.match(outcome.message, /轮次上限 100/)
assert.equal(h.state.get('new-session').phase, 'active')
assert.equal(h.state.get('new-session').activation, 'armed')
assert.equal(h.state.get('new-session').objective, oldGoal.objective)
assert.equal(h.state.get('new-session').maxGoalRounds, oldGoal.maxGoalRounds)
assert.deepEqual(h.calls.map((call) => call.op), ['block', 'create'])

// No active armed goal: handoff must not touch goals. Paused or disarmed
// goals are user/host state and must not be rearmed by a handoff.
for (const goal of [null, { ...oldGoal, phase: 'paused' }, { ...oldGoal, activation: 'disarmed' }]) {
  const skipped = harness({ oldGoal: goal })
  const result = await prepareGoalHandoff(skipped.ctx, {
    oldAgent,
    sessionController: skipped.sessionController,
    newSessionId: 'new-session',
    config: { language: 'zh' },
  })
  assert.equal(result.applicable, false)
  assert.equal(skipped.calls.length, 0)
}

// Fail before blocking when the fresh Session is not usable; leave the old
// goal untouched for the running Session.
{
  const missingAgent = harness({ newAgentAvailable: false })
  await assert.rejects(
    prepareGoalHandoff(missingAgent.ctx, {
      oldAgent,
      sessionController: missingAgent.sessionController,
      newSessionId: 'new-session',
      config: { language: 'zh' },
    }),
    /goal transfer|not available|could not resolve/,
  )
  assert.equal(missingAgent.calls.length, 0)
  assert.equal(missingAgent.state.get('old-session').phase, 'active')
}
{
  const occupied = harness({ newGoal: { id: 'goal-existing', revision: 1, phase: 'active', activation: 'armed' } })
  await assert.rejects(
    prepareGoalHandoff(occupied.ctx, {
      oldAgent,
      sessionController: occupied.sessionController,
      newSessionId: 'new-session',
      config: { language: 'zh' },
    }),
    /already has a goal/,
  )
  assert.equal(occupied.calls.length, 0)
  assert.equal(occupied.state.get('old-session').phase, 'active')
}
{
  const blocked = harness({ blockFail: true })
  await assert.rejects(
    prepareGoalHandoff(blocked.ctx, {
      oldAgent,
      sessionController: blocked.sessionController,
      newSessionId: 'new-session',
      config: { language: 'zh' },
    }),
    /could not stop the old goal/,
  )
  assert.equal(blocked.calls.length, 0)
  assert.equal(blocked.state.get('old-session').phase, 'active')
}

// If the continuation prompt is rejected, the old goal is rearmed. If the
// new goal cannot be armed after the prompt was accepted, the old goal stays
// blocked and the failure is reported (no double automatic writer).
{
  const rollback = harness()
  const prepared = await prepareGoalHandoff(rollback.ctx, {
    oldAgent,
    sessionController: rollback.sessionController,
    newSessionId: 'new-session',
    config: { language: 'zh' },
  })
  assert.equal(await rollbackGoalHandoff(prepared), 'old goal resumed')
  assert.equal(rollback.state.get('old-session').phase, 'active')
  assert.equal(rollback.state.get('old-session').activation, 'armed')
  assert.deepEqual(rollback.calls.map((call) => call.op), ['block', 'resume'])
  assert.equal(rollback.state.get('new-session'), undefined)
}
{
  const failed = harness({ createFail: true })
  const prepared = await prepareGoalHandoff(failed.ctx, {
    oldAgent,
    sessionController: failed.sessionController,
    newSessionId: 'new-session',
    config: { language: 'zh' },
  })
  const result = createFreshGoal(prepared, { language: 'zh' }, failed.ctx)
  assert.equal(result.ok, false)
  assert.match(result.warning, /自动续跑可能停止/)
  assert.equal(failed.state.get('old-session').phase, 'blocked')
  assert.equal(failed.state.get('new-session'), undefined)
}

// The tool guard closes the old Session to further tool calls while a handoff
// is in flight, after it completed, and whenever its goal was handed off.
{
  const inFlight = new Map([['old-session', Promise.resolve()]])
  const guard = createHandoffToolGuard({ get: () => undefined }, inFlight, new Map())
  assert.match(guard({ agent: { id: 'old-session', session: { id: 'old-session' } } }), /handoff is in progress/)
  assert.equal(guard({ agent: { id: 'other-session', session: { id: 'other-session' } } }), undefined)
  const done = createHandoffToolGuard({ get: () => undefined }, new Map(), new Map([['old-session', true]]))
  assert.match(done({ agent: { id: 'old-session', session: { id: 'old-session' } } }), /handed off/)
  assert.equal(done({ agent: { id: 'new-session', session: { id: 'new-session' } } }), undefined)
  const blocked = harness()
  await prepareGoalHandoff(blocked.ctx, {
    oldAgent,
    sessionController: blocked.sessionController,
    newSessionId: 'new-session',
    config: { language: 'zh' },
  })
  const goalGuard = createHandoffToolGuard(blocked.ctx, new Map(), new Map())
  assert.match(goalGuard({ agent: { id: 'old-session', session: { id: 'old-session' } } }), /handed[- ]off/)
  assert.equal(goalGuard({ agent: { id: 'new-session', session: { id: 'new-session' } } }), undefined)
}

// A recorded handoff is reusable only when the old goal was handed off and the
// target Session really has the replacement goal.
{
  const active = harness()
  const activeResult = await reusedHandoffIsComplete(active.ctx, {
    oldAgent,
    sessionController: active.sessionController,
    newSessionId: 'new-session',
  })
  assert.equal(activeResult.complete, false)
  assert.match(activeResult.reason, /still active and armed/)
  const blockedGoal = {
    ...oldGoal,
    revision: 4,
    phase: 'blocked',
    activation: 'disarmed',
    blockedReason: { code: 'handed-off', message: 'handed off' },
  }
  const complete = harness({
    oldGoal: blockedGoal,
    newGoal: { id: 'goal-new', revision: 1, phase: 'active', activation: 'armed', objective: oldGoal.objective, maxGoalRounds: oldGoal.maxGoalRounds },
  })
  assert.equal(
    (await reusedHandoffIsComplete(complete.ctx, { oldAgent, sessionController: complete.sessionController, newSessionId: 'new-session' })).complete,
    true,
  )
  const missing = harness({ oldGoal: blockedGoal })
  const missingResult = await reusedHandoffIsComplete(missing.ctx, {
    oldAgent,
    sessionController: missing.sessionController,
    newSessionId: 'new-session',
  })
  assert.equal(missingResult.complete, false)
  assert.match(missingResult.reason, /no goal/)
}

console.log('goal selftest: ok')
