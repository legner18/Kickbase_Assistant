import { Component, OnInit, inject } from '@angular/core';
import { AuthService } from './core/auth.service';
import { ShellComponent } from './layout/shell/shell.component';
import { LoginComponent } from './pages/login/login.component';

/** Erst anmelden, dann die eigentliche App. Die URL bleibt dabei erhalten. */
@Component({
  selector: 'app-root',
  imports: [ShellComponent, LoginComponent],
  template: `
    @switch (auth.state()) {
      @case ('loggedIn') {
        <app-shell />
      }
      @case ('loggedOut') {
        <app-login />
      }
    }
  `,
})
export class AppComponent implements OnInit {
  protected readonly auth = inject(AuthService);

  ngOnInit(): void {
    void this.auth.check();
  }
}
