import { getRouteApi, useNavigate } from '@tanstack/react-router'
import { useState } from 'react'
import { Alert, AlertDescription } from '@/components/ui/alert'
import { Button } from '@/components/ui/button'
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { returnTo, useAuth } from '@/stores/auth'

const route = getRouteApi('/sign-in')

export default function SignInPage() {
  const { redirect } = route.useSearch()
  const navigate = useNavigate()
  const signIn = useAuth(s => s.signIn)
  const [name, setName] = useState('')

  return (
    <div className="grid min-h-screen place-items-center bg-background p-4">
      <Card className="w-full max-w-sm">
        <CardHeader>
          <div className="mb-2 flex items-center gap-2.5">
            <span className="grid size-8 place-items-center rounded-lg bg-brand font-heading text-lg font-bold text-primary-foreground" aria-hidden>A</span>
            <span className="font-heading text-lg font-medium">Applystart staff</span>
          </div>
          <CardTitle>Sign in</CardTitle>
          <CardDescription>Tell us who you are so holds and sends carry your name.</CardDescription>
        </CardHeader>
        <CardContent className="space-y-4">
          <form className="space-y-4" onSubmit={e => { e.preventDefault(); if (name.trim()) { signIn({ name: name.trim() }); void navigate({ to: returnTo(redirect), replace: true }) } }}>
            <div className="space-y-1.5">
              <Label htmlFor="name">Your name</Label>
              <Input id="name" autoFocus autoComplete="name" value={name} onChange={e => setName(e.target.value)} />
            </div>
            <Button type="submit" className="w-full" disabled={!name.trim()}>Continue</Button>
          </form>
          <Alert variant="warning">
            <AlertDescription>Development sign-in. The server does not check it yet, so it identifies you on screen but does not protect anything.</AlertDescription>
          </Alert>
        </CardContent>
      </Card>
    </div>
  )
}
