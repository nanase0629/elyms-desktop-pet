import { createInterface } from 'node:readline'
import { randomUUID } from 'node:crypto'
import { Context } from '@deepseek-ai/cordis'
import Agents from '@deepseek-ai/dsh-agent'
import AgentLoop from '@deepseek-ai/dsh-agent-loop'
import Session from '@deepseek-ai/dsh-session'
import Projections from '@deepseek-ai/dsh-session-projection'
import Llm, { LlmAdapter } from '@deepseek-ai/dsh-llm'
import SystemPrompt from '@deepseek-ai/dsh-system-prompt'
import Tools, { defineTool } from '@deepseek-ai/dsh-tools'
import * as NativeTools from '@deepseek-ai/dsh-tool-executor-native'

// One private stdio channel per active turn. Only the Windows host can access
// the configured model, MCP credentials and the encrypted published transcript.
const lines = createInterface({ input: process.stdin, crlfDelay: Infinity })
const input = lines[Symbol.asyncIterator]()
const send = frame => process.stdout.write(JSON.stringify(frame) + '\n')
async function receive() {
  const frame = await input.next()
  if (frame.done) throw new Error('host disconnected')
  return JSON.parse(frame.value)
}
async function host(op, fields) {
  send({ op, ...fields })
  return receive()
}

class CompanionAdapter extends LlmAdapter {
  async *stream(options) {
    const receipts = options.messages.filter(m => m.role === 'tool')
      .map(m => m.content.filter(b => b.type === 'text').map(b => b.text).join('\n'))
    const prior = options.messages.find(m => m.source?.kind === 'elyms-published-dialogue')
    const history = prior ? JSON.parse(prior.content[0].text) : []
    const answer = await host('model', { receipts, history })
    let block
    if (Object.hasOwn(answer, 'calls')) {
      block = { type: 'tool-call', id: randomUUID(), name: 'companion_query',
        arguments: JSON.stringify({ batch: JSON.stringify(answer.calls) }) }
    } else {
      if (typeof answer.text !== 'string') throw new Error('invalid model reply')
      block = { type: 'text', text: answer.text }
    }
    yield { type: 'block-start', index: 0, blockType: block.type }
    if (block.type === 'text') yield { type: 'text-delta', index: 0, text: block.text }
    else yield { type: 'tool-call-delta', index: 0, id: block.id, name: block.name, argumentsDelta: block.arguments }
    yield { type: 'block-end', index: 0, block }
    yield { type: 'finish', reason: { kind: block.type === 'text' ? 'stop' : 'tool-calls' } }
  }
}

async function run() {
  const turn = await receive()
  const ctx = new Context()
  try {
    for (const plugin of [Projections, Session, Llm, Tools, NativeTools, Agents])
      await ctx.plugin(plugin)
    await ctx.plugin(SystemPrompt, { includeHarnessIdentity: false, includeRuntimeContext: false, personaPrefix: '曳尔沐' })
    await ctx.plugin(AgentLoop, { agents: [] })
    ctx.llm.registerAdapter(['companion'], new CompanionAdapter())
    ctx.tools.register(defineTool({
      name: 'companion_query', description: '执行桌宠当前已授权的一批查询。',
      parameters: { batch: { type: 'string', required: true } },
      output: { schema: { type: 'string' }, render: (_, text) => [{ type: 'text', text }] },
      async execute({ batch }) {
        const result = await host('execute', { calls: JSON.parse(batch) })
        return result.evidence
      },
    }))
    const { agent } = await ctx.agents.create({ sessionId: randomUUID(), agentOptions: { provider: 'companion', model: 'selected' } })
    if (turn.history?.length) {
      agent.inject({ role: 'user', id: randomUUID(), source: { kind: 'elyms-published-dialogue' },
        content: [{ type: 'text', text: JSON.stringify(turn.history) }] })
    }
    agent.followup({ role: 'user', id: randomUUID(), source: { kind: turn.origin },
      content: [{ type: 'text', text: turn.input }] })
    await agent.whenIdle()
    const messages = agent.session.deriveMessages()
    const last = messages.at(-1)
    if (last?.role !== 'assistant') throw new Error('turn did not commit')
    send({ op: 'done', text: last.content.filter(b => b.type === 'text').map(b => b.text).join('') })
  } finally {
    await ctx.fiber.dispose()
    lines.close()
  }
}
run().catch(error => {
  // Diagnostic classes are useful to the host. Keep message/argument data off stderr.
  send({ op: 'error', code: error.code || error.name || 'runtime' })
  process.exitCode = 1
})
