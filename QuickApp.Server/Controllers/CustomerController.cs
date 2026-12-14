// ---------------------------------------
// Email: quickapp@ebenmonney.com
// Templates: www.ebenmonney.com/templates
// (c) 2024 www.ebenmonney.com/mit-license
// ---------------------------------------

using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using QuickApp.Core.Models;
using QuickApp.Core.Models.Shop;
using QuickApp.Core.Services;
using QuickApp.Core.Services.Shop;
using QuickApp.Server.Services.Email;
using QuickApp.Server.ViewModels.Shop;

namespace QuickApp.Server.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CustomerController : ControllerBase
    {
        private readonly IMapper _mapper;
        private readonly ILogger _logger;
        private readonly IEmailSender _emailSender;
        private readonly ICustomerService _customerService;

        public CustomerController(IMapper mapper, ILogger<CustomerController> logger, IEmailSender emailSender,
            ICustomerService customerService)
        {
            _mapper = mapper;
            _logger = logger;
            _emailSender = emailSender;
            _customerService = customerService;
        }

        [HttpGet]
        public IActionResult Get()
        {
            var allCustomers = _customerService.GetAllCustomersData();
            return Ok(_mapper.Map<IEnumerable<CustomerVM>>(allCustomers));
        }

        [HttpGet("throw")]
        public IEnumerable<CustomerVM> Throw()
        {
            throw new CustomerException($"This is a test exception: {DateTime.Now}");
        }

        [HttpGet("email")]
        public async Task<string> Email()
        {
            var recipientName = "QickApp Tester"; //         <===== Put the recipient's name here
            var recipientEmail = "test@ebenmonney.com"; //   <===== Put the recipient's email here

            var message = EmailTemplates.GetTestEmail(recipientName, DateTime.UtcNow);

            (var success, var errorMsg) = await _emailSender.SendEmailAsync(recipientName, recipientEmail,
                "Test Email from QuickApp", message);

            if (success)
                return "Success";

            return $"Error: {errorMsg}";
        }

        [HttpGet("{id:int}")]
        public async Task<IActionResult> Get(int id, CancellationToken cancellationToken = default)
        {
            var customer = await _customerService.GetCustomerByIdAsync(id, cancellationToken);
            if (customer is null)
                return NotFound();

            return Ok(_mapper.Map<CustomerVM>(customer));
        }

        [HttpPost]
        public async Task<IActionResult> Post([FromBody] CustomerVM? model, CancellationToken cancellationToken = default)
        {
            if (model is null || string.IsNullOrWhiteSpace(model.Name) || string.IsNullOrWhiteSpace(model.Email))
                return BadRequest(new { message = "Name and Email are required." });

            var name = model.Name.Trim();
            var email = model.Email.Trim();
            if (name.Length > 100 || email.Length > 100 ||
                (model.PhoneNumber?.Length ?? 0) > 30 ||
                (model.City?.Length ?? 0) > 50)
                return BadRequest(new { message = "One or more customer fields exceed maximum length." });

            var gender = Enum.TryParse<Gender>(model.Gender, ignoreCase: true, out var parsedGender) &&
                         Enum.IsDefined(typeof(Gender), parsedGender)
                ? parsedGender
                : Gender.None;

            var customer = new Customer
            {
                Name = name,
                Email = email,
                PhoneNumber = model.PhoneNumber,
                Address = model.Address,
                City = model.City,
                Gender = gender
            };

            var created = await _customerService.CreateCustomerAsync(customer, cancellationToken);
            var vm = _mapper.Map<CustomerVM>(created);
            return CreatedAtAction(nameof(Get), new { id = created.Id }, vm);
        }

        [HttpPut("{id}")]
        public void Put(int id, [FromBody] string value)
        {
        }

        [HttpDelete("{id}")]
        public void Delete(int id)
        {
        }
    }
}
